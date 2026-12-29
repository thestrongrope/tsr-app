using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionDraw;

// Slice: POST /admin/competitions/{id}/draw {again} -> draw a Grand quiz's winners and answer the run report. Without again only the places that have no winner are filled; with it every winner is replaced (the replaced rows stay, with when and
// by whom), unless nobody at all can be drawn: then they stand and the message says so. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the quiz (404), a Mega quiz (409), not ended (409). One transaction with the quiz row locked. Winners are drawn with domain/CompetitionDraw.cs among those who passed, are still members,
// are not of an excluded country now and are not left out; each is kept with the name and place of their profile. Event assessment.competition_changed {competitionId, action: drawn|drawn_again}, never a number or a name.

internal static class AdminCompetitionDrawSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionDraw(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/competitions/{id}/draw", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, IQuizRandom random, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.DrawInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var quiz = (await CompetitionStore.FindAsync(tx, number, ct))!;
        if (Refusal(quiz, clock) is { } refused)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, refused);
        }

        var kept = await DrawAsync(tx, quiz, input!.Again, caller!.Token, clock, random, ct);
        await CompetitionStore.EventAsync(tx, number, input.Again ? "drawn_again" : "drawn", clock, ct);
        var report = await CompetitionRun.ReportAsync(tx, quiz, canReset, clock, true, ct);
        await tx.CommitAsync(ct);
        return Results.Json(
            kept ? report with { Message = "Nobody could be drawn, so the winners stay. " + report.Message } : report,
            AssessmentJson.Competitions.RunBody);
    }

    private static string? Refusal(StoredCompetition quiz, TimeProvider clock)
    {
        if (quiz.Settings.Kind == Competition.Mega)
        {
            return "A Mega quiz cannot be drawn yet.";
        }

        return CompetitionRun.HasEnded(quiz, clock) ? null : "The quiz has not ended yet. Draw the winners once it has.";
    }

    /// <summary>True when a second draw found nobody, so the winners were left as they were.</summary>
    private static async Task<bool> DrawAsync(DbTx tx, StoredCompetition quiz, bool again, int by, TimeProvider clock, IQuizRandom random, CancellationToken ct)
    {
        var field = await CompetitionRun.FieldAsync(tx, quiz, clock, ct);
        var standing = again ? [] : field.Winners.Select(w => new Place(w.Prize, w.Place, w.Token)).ToList();
        int[] counts = [.. quiz.Settings.Prizes.Select(p => p.Winners ?? 0)];
        var drawn = CompetitionDraw.Draw(counts, standing, CompetitionDraw.Candidates(field.Entrants), random);
        var episodeId = quiz.Episodes[0].Id!.Value;
        if (again && drawn.Count == 0)
        {
            return field.Winners.Count > 0;
        }

        var now = clock.GetUtcNow();
        if (again)
        {
            await CompetitionEntryStore.ReplaceWinnersAsync(tx, episodeId, by, now, ct);
        }

        foreach (var place in drawn)
        {
            var profile = field.Profiles[place.Token];
            var city = QuizEligibility.NormalizeCityAndCountry(profile.City.UpperWords(), profile.Country.UpperWords()) ?? string.Empty;
            var winner = new StoredWinner(place.Prize, place.Number, place.Token, profile.Name.UpperWords(), city);
            await CompetitionEntryStore.InsertWinnerAsync(tx, quiz.Id, episodeId, winner, by, now, ct);
        }

        return false;
    }
}
