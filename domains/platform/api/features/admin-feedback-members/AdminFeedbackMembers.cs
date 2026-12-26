using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackMembers;

// Slice: GET /admin/feedback/members?q= -> {members: [{token, name}]}: the members a reviewer can record a WhatsApp request for (issue 460; not in PHP). Permission feedback:review. Contract: spec/api.yaml.
// Order: sign-in, feedback:review (403), the admin audit row (its path has no query, so no typed name), 120 searches an hour per reviewer (429), q (422). Email and mobile are neither searched nor answered. Who is found: domain/FeedbackMembers.cs.

internal sealed record FeedbackMemberAnswer(int Token, string Name);

internal sealed record FeedbackMembersAnswer(IReadOnlyList<FeedbackMemberAnswer> Members);

internal static partial class AdminFeedbackMembersSlice
{
    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.members_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapAdminFeedbackMembers(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/feedback/members", HandleAsync).RequireMember();
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, ILogger<FeedbackReviewLog> log, CancellationToken ct)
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
        if (!limit.Allow(FeedbackMembers.SearchBucket, caller.UserId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, FeedbackReview.Throttled);
        }

        // The database cannot take a NUL character.
        var term = context.Request.Query["q"].LastOrDefault() ?? string.Empty;
        if (term.Contains('\0', StringComparison.Ordinal))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "q must be text");
        }

        try
        {
            await using var tx = await source.BeginAsync(ct);
            var found = await FeedbackMembers.SearchAsync(tx, term, ct);
            return Results.Json(new FeedbackMembersAnswer([.. found.Select(m => new FeedbackMemberAnswer(m.Token, m.Name))]), PlatformJson.Answers.FeedbackMembersAnswer);
        }
        catch (Exception e) when (e is DbException or TimeoutException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }
    }
}
