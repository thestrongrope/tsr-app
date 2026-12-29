using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetition;

// Slice: GET /admin/competitions/{id} -> the quiz, its episodes, what it lacks and its version; PUT the same -> save every setting and the episodes. No question and no answer is read here. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the quiz (404), the checks of domain/Competition.cs (422, they need the kind), the version (409), the episodes (422 one that is not this quiz's, 409 one with entries left out, 409 one with questions left out
// without remove_questions). One transaction with the quiz row locked. Event assessment.competition_changed {competitionId, action: saved}.

internal static class AdminCompetitionSlice
{
    public static IEndpointRouteBuilder MapAdminCompetition(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/competitions/{id}", ReadAsync).RequireMember(createsMember: true);
        routes.MapPut("/admin/competitions/{id}", SaveAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ReadAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        var stored = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionStore.FindAsync(tx, number, ct) : null;
        return stored is null ? Refusals.QuizNotFound() : Results.Json(CompetitionBody.From(stored), AssessmentJson.Competitions.CompetitionBody);
    }

    private static async Task<IResult> SaveAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.CompetitionInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var stored = (await CompetitionStore.FindAsync(tx, number, ct))!;
        var checkedInput = CompetitionCheck.Settings(stored.Settings.Kind, input!);
        if (!checkedInput.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, checkedInput.Error!);
        }

        var save = checkedInput.Value!;
        if (save.Version != stored.Version)
        {
            return CompetitionStore.Changed();
        }

        if (await EpisodeRefusalAsync(tx, stored, save, ct) is { } refused)
        {
            return refused;
        }

        await CompetitionStore.UpdateAsync(tx, number, save.Settings, caller!.Token, clock, ct);
        await CompetitionStore.SaveEpisodesAsync(tx, number, save.Episodes, ct);
        await CompetitionStore.EventAsync(tx, number, "saved", clock, ct);
        var saved = await CompetitionStore.FindAsync(tx, number, ct);
        await tx.CommitAsync(ct);
        return Results.Json(CompetitionBody.From(saved!), AssessmentJson.Competitions.CompetitionBody);
    }

    private static async Task<IResult?> EpisodeRefusalAsync(DbTx tx, StoredCompetition stored, CompetitionSave save, CancellationToken ct)
    {
        var sent = save.Episodes.Select(e => e.Id).OfType<int>().ToHashSet();
        if (!sent.IsSubsetOf(stored.Episodes.Select(e => e.Id!.Value)))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "episodes: one of them is not an episode of this quiz");
        }

        foreach (var episode in stored.Episodes.Where(e => !sent.Contains(e.Id!.Value)))
        {
            if (await CompetitionEntryStore.CountAsync(tx, episode.Id!.Value, ct) > 0)
            {
                return Problem.Detail(StatusCodes.Status409Conflict, $"Episode {episode.Number} has entries, so it cannot be removed.");
            }
        }

        var lost = stored.Episodes.FirstOrDefault(e => e.QuestionCount > 0 && !sent.Contains(e.Id!.Value));
        return lost is null || save.RemoveQuestions
            ? null
            : Problem.Detail(StatusCodes.Status409Conflict, $"Episode {lost.Number} has questions. Confirm that they may be removed with it.");
    }
}
