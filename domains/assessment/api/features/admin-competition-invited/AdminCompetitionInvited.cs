using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionInvited;

// Slice: who may try a quiz in testing. GET /admin/competitions/members?q= -> {members: [{token, name}]}, the members to invite (by part of a name or by number; never an email or a mobile);
// PUT /admin/competitions/{id}/invited/{token} {invited} -> invite a member or take them off; answers the run report. Contract: spec/api.yaml.
// Order of a search: quiz:admin (401, 403), 120 searches an hour per caller (429), q (422). Order of a change: quiz:admin (401, 403), body (413, 422), the quiz (404), then for an invitation 409 for a quiz that is not in testing
// and 404 for a number no member has. A number since linked to a member is read as the member's. The quiz row is locked; repeating a change does nothing and sends nothing.
// A new invitation sends the member one alert, in the same transaction; the history of sent alerts leaves it out. Event assessment.competition_changed {competitionId, action: invited_changed}, never a number or a name.

internal static class AdminCompetitionInvitedSlice
{
    private const string SearchBucket = "quiz_invite_search";
    private const int SearchesPerHour = 120;
    private const int SearchWindowSeconds = 3600;

    public static IEndpointRouteBuilder MapAdminCompetitionInvited(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/competitions/members", SearchAsync).RequireMember(createsMember: true);
        routes.MapPut("/admin/competitions/{id}/invited/{token}", SetAsync).RequireMember(createsMember: true);
        return routes;
    }

    /// <summary>The alert's text. Without an app address there is no address to open.</summary>
    public static string AlertBody(string appBase, int quizId)
    {
        const string Text = "It is a test, so its prizes are not real. Please do not share it.";
        return appBase.Length == 0 ? Text : string.Create(CultureInfo.InvariantCulture, $"{Text} Open it at {appBase}/quiz/{quizId}");
    }

    private static async Task<IResult> SearchAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!limit.Allow(SearchBucket, caller!.UserId, SearchesPerHour, SearchWindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, "Too many searches. Please try again later.");
        }

        // The database cannot take a NUL character.
        var term = context.Request.Query["q"].LastOrDefault() ?? string.Empty;
        if (term.Contains('\0', StringComparison.Ordinal))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "q must be text");
        }

        await using var tx = await source.BeginAsync(ct);
        var found = await CompetitionInvitedStore.SearchAsync(tx, term, ct);
        return Results.Json(new InviteMembers(found), AssessmentJson.Competitions.InviteMembers);
    }

    private static async Task<IResult> SetAsync(
        string id, string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.InvitedInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (input!.Invited is not { } invited)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "invited: true or false");
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var quiz = (await CompetitionStore.FindAsync(tx, number, ct))!;
        if (invited && quiz.State != Competition.Testing)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "Only a quiz in testing can have invited members.");
        }

        var member = int.TryParse(token, CultureInfo.InvariantCulture, out var sent) ? (await LinkedTokens.ResolveAsync(tx, [sent], ct))[sent] : 0;
        if (invited && !(await CompetitionEntryStore.ProfilesAsync(tx, [member], ct)).ContainsKey(member))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "No member has this number.");
        }

        var now = clock.GetUtcNow();
        var changed = invited
            ? await CompetitionInvitedStore.AddAsync(tx, number, member, caller!.Token, now, ct)
            : await CompetitionInvitedStore.RemoveAsync(tx, number, member, ct);
        if (changed)
        {
            await CompetitionStore.EventAsync(tx, number, "invited_changed", clock, ct);
        }

        if (changed && invited)
        {
            await AlertAsync(tx, number, member, ShareLinks.Base(configuration), now, ct);
        }

        var report = await CompetitionRun.ReportAsync(tx, quiz, canReset, clock, false, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }

    // A new notification each time: with reuse, a second member would get no inbox copy of the same text. Taken off and invited again is a new invitation.
    private static Task<int> AlertAsync(DbTx tx, int quizId, int member, string appBase, DateTimeOffset now, CancellationToken ct) =>
        NotificationsCommands.AnnounceAsync(
            tx,
            new Announcement(
                "You are invited to try a quiz",
                AlertBody(appBase, quizId),
                string.Create(CultureInfo.InvariantCulture, $"/quiz/{quizId}"),
                "quiz_announcement",
                string.Create(CultureInfo.InvariantCulture, $"quiz-invite:{quizId}:{member}:{now.ToUnixTimeMilliseconds()}"),
                [member],
                Criteria: NotificationsCommands.QuizInviteCriteria,
                ReuseExisting: false),
            ct);
}
