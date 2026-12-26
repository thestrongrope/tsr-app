using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Platform.Api.Features.SubmitFeedback;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackRecord;

// Slice: POST /admin/feedback {clientId, memberToken, text, operational} -> 201 {item, tellResult: null}: record a WhatsApp request as the feedback of the member who asked (issue 460; not in PHP). Permission feedback:review. Contract: spec/api.yaml.
// Order: sign-in, feedback:review (403), the admin audit row, the marks' 120 an hour per reviewer (429), the body (422), then one transaction: the member (404, 409), the lock on their feedback, the member again (a deletion this waited for),
// an earlier row with this clientId (the same content is a retry and is answered as it stands; other content is 409), the row, the event and the message. A stored request is one its asker was told of; any failure rolls all of it back and is 500.
// told_at is not set: this message does not say that the item is handled.

internal static partial class AdminFeedbackRecordSlice
{
    private static readonly FeedbackRefusal OtherDetails =
        new(StatusCodes.Status409Conflict, "This request was already recorded with other details. Look for it in the list before you record it again.");

    /// <summary>What the transaction did: the item (new, or an earlier one sent again), or why there is none.</summary>
    private sealed record Outcome(FeedbackReviewItem? Item, bool IsNew, FeedbackRefusal? Refusal)
    {
        public static Outcome Refused(FeedbackRefusal refusal) => new(null, false, refusal);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.recorded {FeedbackId} {Operator}")]
    private static partial void LogRecorded(ILogger logger, int feedbackId, int @operator);

    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.record_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapAdminFeedbackRecord(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/feedback", HandleAsync).RequireMember();
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, IFeedbackNotice notices, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "feedback:review", AccessTarget.None, ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to do that");
        }

        await PlatformCommands.RecordAdminAccessAsync(context, caller.UserId, caller.Token, await permissions.RoleIdAsync(caller, ct), ct);
        if (!limit.Allow(FeedbackReview.MarkBucket, caller.UserId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, FeedbackReview.Throttled);
        }

        var (body, malformed) = await RequestBodies.ReadAsync(context.Request, ct);
        if (malformed is not null)
        {
            return malformed;
        }

        var read = FeedbackRecord.Read(body!);
        if (!read.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, read.Error!);
        }

        Outcome outcome;
        try
        {
            outcome = await RecordOnceAsync(source, notices, clock, caller.UserId, read.Value!, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }

        return AnswerOf(outcome, log, caller.UserId);
    }

    private static IResult AnswerOf(Outcome outcome, ILogger log, int reviewer)
    {
        if (outcome.Refusal is { } refusal)
        {
            return Problem.Detail(refusal.Status, refusal.Detail);
        }

        var item = outcome.Item!;
        if (outcome.IsNew)
        {
            LogRecorded(log, item.Id, reviewer);
        }

        return Results.Json(new FeedbackItemAnswer(item, null), PlatformJson.Answers.FeedbackItemAnswer, contentType: null, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<Outcome> RecordOnceAsync(NpgsqlDataSource source, IFeedbackNotice notices, TimeProvider clock, int reviewer, FeedbackRecording recording, CancellationToken ct)
    {
        try
        {
            return await RecordAsync(source, notices, clock, reviewer, recording, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation && e.ConstraintName is "uq_feedback_recorder_client" or "uq_feedback_user_client")
        {
            // The clientId was used at the same moment for another member, or by the member themself. The transaction is rolled back by now, so the row that won can be read.
            await using var tx = await source.BeginAsync(ct);
            var member = await FeedbackMembers.ByTokenAsync(tx, recording.MemberToken, ct);
            return (member is null ? null : await EarlierAsync(tx, reviewer, member.UserId, recording, ct)) ?? Outcome.Refused(OtherDetails);
        }
    }

    private static async Task<Outcome> RecordAsync(NpgsqlDataSource source, IFeedbackNotice notices, TimeProvider clock, int reviewer, FeedbackRecording recording, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var asked = await FeedbackMembers.ByTokenAsync(tx, recording.MemberToken, ct);
        if (asked is null)
        {
            return Outcome.Refused(await FeedbackMembers.RefusalAsync(tx, recording.MemberToken, ct));
        }

        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await FeedbackLock.TakeAsync(tx, asked.UserId, ct);

        // Separate statements after the lock: each sees what was committed while this one waited.
        var member = await FeedbackMembers.ByTokenAsync(tx, recording.MemberToken, ct);
        if (member is null)
        {
            return Outcome.Refused(await FeedbackMembers.RefusalAsync(tx, recording.MemberToken, ct));
        }

        if (member.UserId != asked.UserId)
        {
            throw new InvalidOperationException("The account of the member number changed while its feedback was being locked.");
        }

        if (await EarlierAsync(tx, reviewer, member.UserId, recording, ct) is { } earlier)
        {
            return earlier;
        }

        var item = await StoreAsync(tx, clock, reviewer, member.UserId, recording, ct);
        await notices.SendAsync(tx, FeedbackRecord.NoticeOf(item.Id, member.Token, item.Text), ct);
        await tx.CommitAsync(ct);
        return new Outcome(item, true, null);
    }

    /// <summary>What this reviewer already recorded with the clientId; null when nothing. The text is compared here, not in SQL: the column ignores letter case.</summary>
    private static async Task<Outcome?> EarlierAsync(DbTx tx, int reviewer, int userId, FeedbackRecording recording, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"select id, user_id, message::text as message, is_operational from platform.feedback where recorded_by = {reviewer} and client_id = {recording.ClientId.Value}::citext limit 1",
            row => (Id: row.Int("id"), UserId: row.IntOrNull("user_id"), Text: row.Text("message"), Operational: row.Bool("is_operational")),
            ct);
        if (rows.Count == 0)
        {
            return null;
        }

        var row = rows[0];
        var same = row.UserId == userId && row.Operational == recording.Operational && string.Equals(row.Text, recording.Text.Value, StringComparison.Ordinal);
        return same ? new Outcome(await FeedbackReview.ItemAsync(tx, row.Id, ct), false, null) : Outcome.Refused(OtherDetails);
    }

    private static async Task<FeedbackReviewItem> StoreAsync(DbTx tx, TimeProvider clock, int reviewer, int userId, FeedbackRecording recording, CancellationToken ct)
    {
        var id = await tx.ScalarAsync<int>(
            $"""
            insert into platform.feedback (user_id, client_id, message, recorded_by, is_operational)
            values ({userId}, {recording.ClientId.Value}, {recording.Text.Value}, {reviewer}, {recording.Operational}) returning id
            """,
            ct) ?? throw new InvalidOperationException("The feedback insert returned no id");
        await Outbox.WriteAsync(tx, "platform.feedback_submitted", new FeedbackSubmitted(id, userId, clock.GetUtcNow()), PlatformJson.Default.FeedbackSubmitted, clock, ct);
        return (await FeedbackReview.ItemAsync(tx, id, ct))!;
    }
}
