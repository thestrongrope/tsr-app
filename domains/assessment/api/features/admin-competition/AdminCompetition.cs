using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetition;

// Slice: GET /admin/competitions/{id} -> the quiz, its episodes, what it lacks and its version; PUT the same -> save every setting and the episodes. No question and no answer is read here. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the quiz (404), the checks of domain/Competition.cs (422, they need the kind), an excluded country that is not in the country list (422; platform's Geo, no check while the list is empty; one that is, is saved as the list spells it), the version (409), the episodes (422 one that is not this quiz's, 409 one with entries left out or whose start is moved into the future, 409 one with questions left out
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
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, Geo geo, TimeProvider clock, CancellationToken ct)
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

        // Asked before the transaction: the country list is read on its own connection, and a request holds one at a time.
        var (unlisted, countries) = await ListedCountriesAsync(geo, input!.ExcludedCountries, ct);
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

        if (unlisted is not null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, $"Excluded countries: \"{unlisted}\" is not in the country list. Check its spelling.");
        }

        var save = checkedInput.Value!;
        if (save.Version != stored.Version)
        {
            return CompetitionStore.Changed();
        }

        if (await EpisodeRefusalAsync(tx, stored, save, clock.GetUtcNow(), ct) is { } refused)
        {
            return refused;
        }

        var settings = countries is null ? save.Settings : save.Settings with { ExcludedCountries = countries };
        await CompetitionStore.UpdateAsync(tx, number, settings, caller!.Token, clock, ct);
        await CompetitionStore.SaveEpisodesAsync(tx, number, save.Episodes, ct);
        await CompetitionStore.EventAsync(tx, number, "saved", clock, ct);
        var saved = await CompetitionStore.FindAsync(tx, number, ct);
        await tx.CommitAsync(ct);
        return Results.Json(CompetitionBody.From(saved!), AssessmentJson.Competitions.CompetitionBody);
    }

    // The first sent country that no member's profile could hold (membership checks profiles against the same list), or else the sent countries as that list spells them: the draw and the
    // entry check compare with accents, which the list's own matching ignores. Neither while the list is not loaded. A list that fails its own checks is left to them.
    private static async Task<(string? Unlisted, IReadOnlyList<string>? Countries)> ListedCountriesAsync(Geo geo, IReadOnlyList<string?>? sent, CancellationToken ct)
    {
        if (sent is null || CompetitionCheck.Countries(sent) is not null || !await geo.HasCountriesAsync(ct))
        {
            return (null, null);
        }

        List<string> listed = [];
        foreach (var name in sent.Select(c => c!.Trim()).Where(c => c.Length > 0))
        {
            if (await geo.CountryByNameAsync(name, ct) is not { } country)
            {
                return (name, null);
            }

            listed.Add(country.Name);
        }

        return (null, listed);
    }

    private static async Task<IResult?> EpisodeRefusalAsync(DbTx tx, StoredCompetition stored, CompetitionSave save, DateTimeOffset now, CancellationToken ct)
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

        foreach (var episode in save.Episodes.Where(e => e.Id is not null && (e.StartsAt is null || e.StartsAt > now)))
        {
            var before = stored.Episodes.First(e => e.Id == episode.Id);
            if (before.StartsAt != episode.StartsAt && await CompetitionEntryStore.CountAsync(tx, before.Id!.Value, ct) > 0)
            {
                return Problem.Detail(StatusCodes.Status409Conflict, $"Episode {before.Number} has entries, so its start cannot move into the future.");
            }
        }

        var lost = stored.Episodes.FirstOrDefault(e => e.QuestionCount > 0 && !sent.Contains(e.Id!.Value));
        return lost is null || save.RemoveQuestions
            ? null
            : Problem.Detail(StatusCodes.Status409Conflict, $"Episode {lost.Number} has questions. Confirm that they may be removed with it.");
    }
}
