using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.MyFeedback;

// Slice: GET /feedback?page=&pageSize= -> {items, total, page, pageSize}: the caller's own feedback, newest first, each with its state (issue 459; not in PHP). Contract: spec/api.yaml.
// Permission feedback:create: whoever may send may see what they sent. The caller's user id is the only filter and never comes from the request. An answer names no reviewer.

/// <summary><c>Note</c> is what TSR told the member and <c>ReleasedVersion</c> the version it was released in, while the item is closed; null otherwise.</summary>
internal sealed record MyFeedbackItem(int Id, string Text, string CreatedAt, string State, string? Note, string? ReleasedVersion);

internal sealed record MyFeedbackPage(IReadOnlyList<MyFeedbackItem> Items, long Total, long Page, int PageSize);

internal static partial class MyFeedbackSlice
{
    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.mine_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapMyFeedback(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/feedback", HandleAsync).RequireMember();
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, ILogger<FeedbackReviewLog> log, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "feedback:create", AccessTarget.None, ct))
        {
            return Problem.Forbidden();
        }

        var (page, pageSize) = FeedbackReview.PagingOf(context);
        try
        {
            var items = await ItemsAsync(source, caller.UserId, FeedbackReview.OffsetOf(page, pageSize), pageSize, ct);
            var total = await source.ListAsync($"select count(*) as total from platform.feedback where user_id = {caller.UserId}", row => row.Long("total"), ct);
            return Results.Json(new MyFeedbackPage(items, total.Single(), page, pageSize), PlatformJson.Answers.MyFeedbackPage);
        }
        catch (Exception e) when (e is DbException or TimeoutException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }
    }

    private static async Task<IReadOnlyList<MyFeedbackItem>> ItemsAsync(NpgsqlDataSource source, int userId, long offset, int limit, CancellationToken ct) =>
        await source.ListAsync(
            $"""
            select id, message::text as message, created_at, handled_at, started_at, told_note::text as told_note, released_version::text as released_version
            from platform.feedback
            where user_id = {userId}
            order by created_at desc, id desc
            limit {limit} offset {offset}
            """,
            ItemOf,
            ct);

    private static MyFeedbackItem ItemOf(DbRow row)
    {
        var state = FeedbackState.Of(row.InstantOrNull("handled_at"), row.InstantOrNull("started_at"));
        var note = row.TextOrNull("told_note");
        var releasedVersion = row.TextOrNull("released_version");
        return new MyFeedbackItem(
            row.Int("id"),
            PhpText.HtmlDecode(row.Text("message")),
            FeedbackReview.Stamp(row.Instant("created_at"))!,
            state,
            state == FeedbackState.Closed ? note : null,
            state == FeedbackState.Closed ? releasedVersion : null);
    }
}
