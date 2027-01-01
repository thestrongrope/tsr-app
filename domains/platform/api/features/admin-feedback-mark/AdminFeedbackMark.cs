using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackMark;

// Slice: POST /admin/feedback/{id}/handle and /unhandle -> {item, tellResult}: mark one feedback item handled or unhandled. One slice for both, as PHP shares api_feedback_set_handled. Permission feedback:review. Contract: spec/api.yaml.
// PHP: routes/feedback_admin.php api_feedback_set_handled, models/feedback.php markHandled and markUnhandled. Order as PHP: sign-in, feedback:review (403), the id (404 "Feedback item not found" for anything but 1 to 18 ASCII digits above 0, before the audit row and
// the count), the admin audit row, 120 marks an hour per reviewer across both routes (429), then one transaction. A well-formed id of no item is 404 after the audit row and the count. A repeat of the mark changes nothing and logs nothing.
// Not PHP: the row is locked (select ... for update) so two reviewers cannot both log a change, and the handled time is the API's clock. A database failure rolls back and is 500 "Something went wrong. Try again.".
// Telling the sender (issue 437, not PHP): handle reads an optional {tellSender, note, releasedVersion} after the count (422 for a bad one; no body is "do not tell", which is what older apps send). The message is recorded and queued on
// the same transaction as the mark, so an item marked told was told; any failure rolls both back. The sender is told once: told_at stays when the item is marked unhandled. Unhandle ignores a body.
// Unhandling a handled item also forgets that work had started, so it is received again (issue 459).
// The released version is part of the mark, told or not: a repeat keeps it, unhandle clears it, and the next handle writes its own.

internal static partial class AdminFeedbackMarkSlice
{
    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.handled {FeedbackId} {Operator}")]
    private static partial void LogHandled(ILogger logger, long feedbackId, int @operator);

    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.unhandled {FeedbackId} {Operator} {PreviousHandler} {PreviousHandledAt}")]
    private static partial void LogUnhandled(ILogger logger, long feedbackId, int @operator, int? previousHandler, string? previousHandledAt);

    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.update_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapAdminFeedbackMark(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/feedback/{id}/handle", HandleAsync).RequireMember();
        routes.MapPost("/admin/feedback/{id}/unhandle", UnhandleAsync).RequireMember();
        return routes;
    }

    private static Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, IFeedbackNotice notices, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct) =>
        MarkAsync(true, id, context, source, permissions, limit, notices, clock, log, ct);

    private static Task<IResult> UnhandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, IFeedbackNotice notices, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct) =>
        MarkAsync(false, id, context, source, permissions, limit, notices, clock, log, ct);

    private static async Task<IResult> MarkAsync(bool handled, string rawId, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, IFeedbackNotice notices, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct)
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

        var id = FeedbackReview.IdOf(rawId);
        if (id is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, FeedbackReview.NotFound);
        }

        await PlatformCommands.RecordAdminAccessAsync(context, caller.UserId, caller.Token, await permissions.RoleIdAsync(caller, ct), ct);

        // The limiter's parameter is called token; PHP keys this bucket by the user id, so that is what it is given.
        if (!limit.Allow(FeedbackReview.MarkBucket, caller.UserId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, FeedbackReview.Throttled);
        }

        FeedbackAsk? ask = null;
        if (handled)
        {
            var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
            if (refusal is not null)
            {
                return refusal;
            }

            var read = FeedbackReply.Read(body!);
            if (!read.IsSuccess)
            {
                return Problem.Detail(StatusCodes.Status422UnprocessableEntity, read.Error!);
            }

            ask = read.Value;
        }

        FeedbackWrites.Marked marked;
        try
        {
            marked = await SetAsync(source, notices, clock, id.Value, caller.UserId, ask, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }

        if (marked.Item is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, FeedbackReview.NotFound);
        }

        LogChange(log, handled, marked, id.Value, caller.UserId);
        return Results.Json(new FeedbackItemAnswer(marked.Item, marked.TellResult), PlatformJson.Answers.FeedbackItemAnswer);
    }

    /// <param name="ask">What the reviewer asked for; null marks the item unhandled.</param>
    private static async Task<FeedbackWrites.Marked> SetAsync(NpgsqlDataSource source, IFeedbackNotice notices, TimeProvider clock, long id, int reviewer, FeedbackAsk? ask, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var marked = await FeedbackWrites.MarkAsync(tx, notices, clock, id, reviewer, ask, ct);
        if (marked.Item is not null)
        {
            await tx.CommitAsync(ct);
        }

        return marked;
    }

    // The events carry ids and times only, never the message text. The previous handler is a users.id, as PHP logs it; the previous time is ISO 8601 in UTC.
    private static void LogChange(ILogger<FeedbackReviewLog> log, bool handled, FeedbackWrites.Marked marked, long id, int reviewer)
    {
        if (!marked.Changed)
        {
            return;
        }

        if (handled)
        {
            LogHandled(log, id, reviewer);
            return;
        }

        var previousAt = marked.PreviousHandledAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        LogUnhandled(log, id, reviewer, marked.PreviousHandler, previousAt);
    }
}
