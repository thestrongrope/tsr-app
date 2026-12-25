using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackStart;

// Slice: POST /admin/feedback/{id}/start and /unstart -> {item, tellResult: null}: work on an item has started, or it goes back to received (issue 459; not in PHP). Permission feedback:review. Contract: spec/api.yaml.
// The order of the checks is that of the two marks (admin-feedback-mark), and the hourly limit is theirs: 120 an hour per reviewer cover all four. A closed item is 409. A repeat changes nothing and logs nothing.
// The row is locked, so a reviewer who closes the item at the same moment wins whichever comes first. Nothing is sent to the member: they see the state in GET /feedback.

internal static partial class AdminFeedbackStartSlice
{
    public const string Closed = "This feedback is closed. Mark it unhandled first.";

    /// <summary>What the transaction found: the item as it stands (null: no such item), and whether it was closed or this call changed it.</summary>
    private sealed record Outcome(FeedbackReviewItem? Item, bool WasClosed, bool Changed);

    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.started {FeedbackId} {Operator}")]
    private static partial void LogStarted(ILogger logger, long feedbackId, int @operator);

    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.unstarted {FeedbackId} {Operator}")]
    private static partial void LogUnstarted(ILogger logger, long feedbackId, int @operator);

    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.update_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapAdminFeedbackStart(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/feedback/{id}/start", StartAsync).RequireMember();
        routes.MapPost("/admin/feedback/{id}/unstart", UnstartAsync).RequireMember();
        return routes;
    }

    private static Task<IResult> StartAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct) =>
        SetAsync(true, id, context, source, permissions, limit, clock, log, ct);

    private static Task<IResult> UnstartAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct) =>
        SetAsync(false, id, context, source, permissions, limit, clock, log, ct);

    private static async Task<IResult> SetAsync(bool start, string rawId, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct)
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

        // The limiter's parameter is called token; this bucket is keyed by the user id, as the marks key it.
        if (!limit.Allow(FeedbackReview.MarkBucket, caller.UserId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, FeedbackReview.Throttled);
        }

        Outcome outcome;
        try
        {
            outcome = await SaveAsync(source, id.Value, start ? clock.GetUtcNow() : null, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }

        return AnswerOf(outcome, start, id.Value, caller.UserId, log);
    }

    /// <param name="startedAt">The time work started; null puts the item back to received.</param>
    private static async Task<Outcome> SaveAsync(NpgsqlDataSource source, long id, DateTimeOffset? startedAt, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var locked = await tx.ListAsync(
            $"select handled_at, started_at from platform.feedback where id = {id} for update",
            row => (Closed: row.InstantOrNull("handled_at") is not null, Started: row.InstantOrNull("started_at") is not null),
            ct);
        if (locked.Count == 0)
        {
            return new Outcome(null, false, false);
        }

        var (closed, started) = locked[0];
        var changed = !closed && started != (startedAt is not null);
        if (changed)
        {
            await tx.ExecuteAsync($"update platform.feedback set started_at = {startedAt} where id = {id}", ct);
        }

        var item = await FeedbackReview.ItemAsync(tx, id, ct);
        await tx.CommitAsync(ct);
        return new Outcome(item, closed, changed);
    }

    private static IResult AnswerOf(Outcome outcome, bool start, long id, int reviewer, ILogger<FeedbackReviewLog> log)
    {
        if (outcome.Item is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, FeedbackReview.NotFound);
        }

        if (outcome.WasClosed)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, Closed);
        }

        if (outcome.Changed && start)
        {
            LogStarted(log, id, reviewer);
        }
        else if (outcome.Changed)
        {
            LogUnstarted(log, id, reviewer);
        }

        return Results.Json(new FeedbackItemAnswer(outcome.Item, null), PlatformJson.Answers.FeedbackItemAnswer);
    }
}
