using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionState;

// Slice: POST /admin/competitions/{id}/state {state: live|testing, version} -> Make live or Back to testing; answers the run report. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the quiz (404), the version (409). To live (409 each): something missing (named, domain/CompetitionReadiness.cs), test entries not cleared. To testing: 409 once anyone has entered. To live also opens entries closed in testing and drops the invitations.
// The first time a quiz goes live every member is told, as for a Google quiz (domain/QuizSettingsRefresh.cs), in the same transaction; a failing announcement leaves the quiz live. competitions.announced_at keeps it to once.
// Event assessment.competition_changed {competitionId, action: state_changed}.

internal static class AdminCompetitionStateSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionState(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/competitions/{id}/state", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, ILoggerFactory loggers, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.StateInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (input!.State is not (Competition.Live or Competition.Testing) || input.Version is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "state: live or testing, with the version of the quiz");
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var quiz = (await CompetitionStore.FindAsync(tx, number, ct))!;
        if (quiz.Version != input.Version)
        {
            return CompetitionStore.Changed();
        }

        if (quiz.State != input.State)
        {
            if (await RefusalAsync(tx, quiz, input.State, ct) is { } refused)
            {
                return Problem.Detail(StatusCodes.Status409Conflict, refused);
            }

            await CompetitionStore.SetStateAsync(tx, number, input.State, caller!.Token, clock, ct);
            await CompetitionStore.EventAsync(tx, number, "state_changed", clock, ct);
            if (input.State == Competition.Live)
            {
                await CompetitionInvitedStore.ClearAsync(tx, number, ct);
                await AnnounceOnceAsync(tx, quiz, clock, loggers.CreateLogger("Tsr.Assessment.Api.CompetitionState"), ct);
            }
        }

        var report = await CompetitionRun.ReportAsync(tx, (await CompetitionStore.FindAsync(tx, number, ct))!, canReset, clock, false, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }

    private static async Task<string?> RefusalAsync(DbTx tx, StoredCompetition quiz, string state, CancellationToken ct)
    {
        if (state == Competition.Testing)
        {
            return await CompetitionEntryStore.AnyAsync(tx, quiz.Id, ct)
                ? "Members have entered this quiz, so it cannot go back to testing: their entries would be lost."
                : null;
        }

        var missing = CompetitionReadiness.Missing(quiz.Settings, quiz.Episodes);
        if (missing.Count > 0)
        {
            return "This quiz cannot be made live yet. " + string.Join(' ', missing);
        }

        return await CompetitionEntryStore.AnyAsync(tx, quiz.Id, ct) ? "Clear the test entries first." : null;
    }

    private static async Task AnnounceOnceAsync(DbTx tx, StoredCompetition quiz, TimeProvider clock, ILogger log, CancellationToken ct)
    {
        if (await CompetitionStore.WasAnnouncedAsync(tx, quiz.Id, ct))
        {
            return;
        }

        var settings = quiz.Settings;
        var kind = CompetitionRules.KindName(settings.Kind);
        var announcement = QuizSettingsRefresh.AnnouncementOf(
            settings.Title.Length > 0 ? settings.Title : kind + " Quiz",
            kind,
            CompetitionRules.When(settings.RegistrationAt!.Value),
            CompetitionRules.When(quiz.Episodes[0].StartsAt!.Value),
            string.Create(CultureInfo.InvariantCulture, $"quiz-announce:competition:{quiz.Id}"));
        if (await QuizSettingsRefresh.TryAnnounceAsync(tx, announcement, log, ct))
        {
            await CompetitionStore.SetAnnouncedAsync(tx, quiz.Id, clock.GetUtcNow(), ct);
        }
    }
}
