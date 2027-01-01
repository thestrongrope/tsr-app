using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackRecord;

// Slice: POST /admin/feedback {clientId, memberToken, text, operational} -> 201 {item, tellResult: null}: record a WhatsApp request as the feedback of the member who asked (issue 460; not in PHP). Permission feedback:review. Contract: spec/api.yaml.
// Order: sign-in, feedback:review (403), the admin audit row, the marks' 120 an hour per reviewer (429), the body (422), then one transaction: the member (404, 409), the lock on their feedback, the member again (a deletion this waited for),
// an earlier row with this clientId (the same content is a retry and is answered as it stands; other content is 409), the row, the event and the message. A stored request is one its asker was told of; any failure rolls all of it back and is 500.
// told_at is not set: this message does not say that the item is handled.

internal static partial class AdminFeedbackRecordSlice
{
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

        FeedbackWrites.Recorded outcome;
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

    private static IResult AnswerOf(FeedbackWrites.Recorded outcome, ILogger log, int reviewer)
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

    private static async Task<FeedbackWrites.Recorded> RecordOnceAsync(NpgsqlDataSource source, IFeedbackNotice notices, TimeProvider clock, int reviewer, FeedbackRecording recording, CancellationToken ct)
    {
        try
        {
            await using var tx = await source.BeginAsync(ct);
            var recorded = await FeedbackWrites.RecordAsync(tx, notices, clock, reviewer, recording, ct);
            if (recorded.IsNew)
            {
                await tx.CommitAsync(ct);
            }

            return recorded;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation && e.ConstraintName is "uq_feedback_recorder_client" or "uq_feedback_user_client")
        {
            // The clientId was used at the same moment for another member, or by the member themself. The transaction is rolled back by now, so the row that won can be read.
            await using var tx = await source.BeginAsync(ct);
            var member = await FeedbackMembers.ByTokenAsync(tx, recording.MemberToken, ct);
            var earlier = member is null ? null : await FeedbackWrites.EarlierAsync(tx, reviewer, member.UserId, recording, ct);
            return earlier ?? FeedbackWrites.Recorded.Refused(FeedbackWrites.OtherDetails);
        }
    }
}
