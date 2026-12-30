using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionDraw;

// Slice: POST /admin/competitions/{id}/draw {again, kind} -> draw winners and answer the run report. Without again only the places that have no winner are filled; with it they are replaced (the replaced rows stay, with when and by whom),
// unless nobody at all can be drawn: then they stand and the message says so. A Grand quiz has one draw, once it has ended or its entries are closed. A Mega quiz has: daily (every started episode; again only the latest episode that has winners),
// and mega and mega_student (one winner each, once every episode has winners; drawn once, never again). Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the quiz (404), the kind (422), the quiz not ready for that draw (409). One transaction with the quiz row locked. Winners are drawn with domain/CompetitionDraw.cs and domain/CompetitionMega.cs
// among those who passed, are still members, are not of an excluded country now and are not left out; each is kept with the name and place of their profile. Event assessment.competition_changed {competitionId, action: drawn|drawn_again},
// never a number or a name.

internal static class AdminCompetitionDrawSlice
{
    private const string Daily = "daily";
    private const string Mega = "mega";
    private const string MegaStudent = "mega_student";

    /// <summary>What one draw works with, in its transaction.</summary>
    private sealed record Draw(DbTx Tx, StoredCompetition Quiz, CompetitionField Field, int By, TimeProvider Clock, IQuizRandom Random);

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
        var kind = input!.Kind ?? Daily;
        if (Invalid(quiz, kind) is { } invalid)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, invalid);
        }

        var field = await CompetitionRun.FieldAsync(tx, quiz, clock, ct);
        if (Refusal(quiz, field, kind, input.Again, clock) is { } refused)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, refused);
        }

        var draw = new Draw(tx, quiz, field, caller!.Token, clock, random);
        var report = kind == Daily
            ? await DailyAsync(draw, input.Again, canReset, ct)
            : await OverallAsync(draw, kind == Mega ? CompetitionMega.MegaPrize : CompetitionMega.StudentPrize, canReset, ct);
        await CompetitionStore.EventAsync(tx, number, input.Again ? "drawn_again" : "drawn", clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }

    private static string? Invalid(StoredCompetition quiz, string kind)
    {
        if (kind is not (Daily or Mega or MegaStudent))
        {
            return "kind: daily, mega or mega_student";
        }

        return quiz.Settings.Kind == Competition.Grand && kind != Daily ? "A Grand quiz has one draw." : null;
    }

    private static string? Refusal(StoredCompetition quiz, CompetitionField field, string kind, bool again, TimeProvider clock)
    {
        if (quiz.Settings.Kind == Competition.Grand)
        {
            return CompetitionRun.IsOver(quiz, clock) ? null : "The quiz has not ended yet. Draw the winners once it has.";
        }

        if (kind != Daily)
        {
            var without = quiz.Episodes.Where(e => !field.Winners.Any(w => w.EpisodeId == e.Id)).Select(e => e.Number).ToList();
            return without.Count == 0
                ? null
                : "Every episode needs its winners first. Without winners: " + (without.Count == 1 ? "episode " : "episodes ") + string.Join(", ", without) + ".";
        }

        if (again)
        {
            return field.Winners.Any(w => w.EpisodeId is not null) ? null : "No episode has winners yet.";
        }

        return CompetitionMegaReport.Passers(quiz, field, clock).Count > 0 ? null : "No episode has started yet.";
    }

    private static Task<RunBody> DailyAsync(Draw draw, bool again, bool canReset, CancellationToken ct) =>
        draw.Quiz.Settings.Kind == Competition.Grand ? GrandAsync(draw, again, canReset, ct) : EpisodesAsync(draw, again, canReset, ct);

    private static async Task<RunBody> GrandAsync(Draw draw, bool again, bool canReset, CancellationToken ct)
    {
        var (quiz, field) = (draw.Quiz, draw.Field);
        var standing = again ? [] : field.Winners.Select(w => new Place(w.Prize, w.Place, w.Token)).ToList();
        int[] counts = [.. quiz.Settings.Prizes.Select(p => p.Winners ?? 0)];
        var drawn = CompetitionDraw.Draw(counts, standing, CompetitionDraw.Candidates(field.Entrants), draw.Random);
        var episodeId = quiz.Episodes[0].Id!.Value;
        if (again && drawn.Count == 0)
        {
            return await KeptAsync(draw, field.Winners.Count > 0, canReset, ct);
        }

        if (again)
        {
            await CompetitionEntryStore.ReplaceWinnersAsync(draw.Tx, episodeId, draw.By, draw.Clock.GetUtcNow(), ct);
        }

        foreach (var place in drawn)
        {
            await KeepAsync(draw, place, episodeId, ct);
        }

        return await ReportAsync(draw, canReset, ct);
    }

    /// <summary>A Mega quiz's daily draw: the empty places of every started episode, or, again, all places of the latest episode that has winners.</summary>
    private static async Task<RunBody> EpisodesAsync(Draw draw, bool again, bool canReset, CancellationToken ct)
    {
        var (quiz, field) = (draw.Quiz, draw.Field);
        var episodes = CompetitionMegaReport.Passers(quiz, field, draw.Clock);
        var latest = again ? quiz.Episodes.Last(e => field.Winners.Any(w => w.EpisodeId == e.Id)).Id!.Value : (int?)null;
        var holders = field.Winners.Where(w => latest is null || w.EpisodeId != latest).Select(w => w.Token).ToList();
        var standing = field.Winners.Where(w => latest is null && w.EpisodeId is not null).Select(w => new EpisodeWinner(w.EpisodeId!.Value, w.Place, w.Token)).ToList();
        var drawn = CompetitionMega.Daily([.. episodes.Where(e => latest is null || e.EpisodeId == latest)], CompetitionMegaReport.Winners(quiz), standing, holders, draw.Random);
        if (latest is { } replaced)
        {
            if (drawn.Count == 0)
            {
                return await KeptAsync(draw, true, canReset, ct);
            }

            await CompetitionEntryStore.ReplaceWinnersAsync(draw.Tx, replaced, draw.By, draw.Clock.GetUtcNow(), ct);
        }

        foreach (var winner in drawn)
        {
            await KeepAsync(draw, new Place(1, winner.Place, winner.Token), winner.EpisodeId, ct);
        }

        return await ReportAsync(draw, canReset, ct);
    }

    /// <summary>The Mega winner or the TSR student winner: one, among those who passed the minimum and hold no daily prize. Once drawn it stays.</summary>
    private static async Task<RunBody> OverallAsync(Draw draw, int prize, bool canReset, CancellationToken ct)
    {
        var (quiz, field) = (draw.Quiz, draw.Field);
        var name = prize == CompetitionMega.MegaPrize ? "Mega" : "TSR student";
        if (field.Winners.Any(w => w.EpisodeId is null && w.Prize == prize))
        {
            return await OverallReportAsync(draw, $"The {name} winner is already drawn.", canReset, ct);
        }

        var minimum = CompetitionMegaReport.Minimum(quiz);
        var daily = field.Winners.Where(w => w.EpisodeId is not null).Select(w => w.Token).ToHashSet();
        var candidates = CompetitionMega.Overall(CompetitionMegaReport.Passers(quiz, field, draw.Clock), minimum, daily);
        if (prize == CompetitionMega.StudentPrize)
        {
            var students = await QuizAdmin.StudentsAsync(draw.Tx, ct);
            candidates = [.. candidates.Where(students.Contains)];
        }

        if (QuizDraw.CalcWinner(candidates, new HashSet<int>(), draw.Random) is not { } token)
        {
            var who = prize == CompetitionMega.MegaPrize ? "member" : "TSR student";
            var episodes = minimum == 1 ? "episode" : "episodes";
            var message = string.Create(CultureInfo.InvariantCulture, $"Nobody could be drawn for the {name} prize: no {who} who passed at least {minimum} {episodes} is still without a prize.");
            return await OverallReportAsync(draw, message, canReset, ct);
        }

        await KeepAsync(draw, new Place(prize, 1, token), null, ct);
        return await OverallReportAsync(draw, null, canReset, ct);
    }

    private static async Task<RunBody> OverallReportAsync(Draw draw, string? message, bool canReset, CancellationToken ct) =>
        await ReportAsync(draw, canReset, ct) with { Message = message };

    /// <summary>The report of a second draw that found nobody, so the winners were left as they were.</summary>
    private static async Task<RunBody> KeptAsync(Draw draw, bool any, bool canReset, CancellationToken ct)
    {
        var report = await ReportAsync(draw, canReset, ct);
        return any ? report with { Message = "Nobody could be drawn, so the winners stay. " + report.Message } : report;
    }

    private static Task<RunBody> ReportAsync(Draw draw, bool canReset, CancellationToken ct) =>
        CompetitionRun.ReportAsync(draw.Tx, draw.Quiz, canReset, draw.Clock, true, ct);

    private static Task KeepAsync(Draw draw, Place place, int? episodeId, CancellationToken ct)
    {
        var profile = draw.Field.Profiles[place.Token];
        var city = QuizEligibility.NormalizeCityAndCountry(profile.City.UpperWords(), profile.Country.UpperWords()) ?? string.Empty;
        var overall = draw.Quiz.Settings.Kind == Competition.Mega && episodeId is null;
        var label = overall ? string.Empty : draw.Quiz.Settings.Prizes[place.Prize - 1].Label!;
        var winner = new StoredWinner(place.Prize, place.Number, place.Token, profile.Name.UpperWords(), city, episodeId, label);
        return CompetitionEntryStore.InsertWinnerAsync(draw.Tx, draw.Quiz.Id, winner, draw.By, draw.Clock.GetUtcNow(), ct);
    }
}
