using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminQuizStats;

// Slice: GET /admin/quiz/stats?only_winners&only_students&max -> the quiz competition's participation by city. Contract: spec/api.yaml.
// PHP: web/score/stats.php get_quiz_stats (no filter), reached from score/quiz_admin.php?action=stats (a page, no API route in PHP). Order: quiz:admin (401, 403), then the read. Reads only: no lock, no sheet.
// Figures: per city the distinct members who took part and their count per episode (the cities by members, descending, ties in order of first appearance); the totals row: participants (submissions per episode, distinct members overall),
// valid members (the sum over the cities) and winners (the Mega winners count in the total only). City key: the scoreboard's stored "City, Country" split at the comma, lowered, capitalised and normalised again (domain/QuizStats.cs).
// Filters as PHP: only_winners keeps members with a full score in some episode, only_students keeps members enrolled in an active class (classes.v_enrolments, classes.v_classes), max (default 30, below 1 gives 30) limits the city rows, not the totals.
// No gender scope: PHP applies none, quiz:admin sees every member.
// Deviations from PHP: the per-episode figures are keyed by episode number, ascending (PHP prints them in the order it met them, so its columns can drift from the headers); max is capped at 1000 (PHP has no cap);
// stats_as_of is the download time as stored, or null when nothing was downloaded (PHP shows the current time); an empty Mega winner is not counted (PHP would count it).

internal static class AdminQuizStatsSlice
{
    private const int DefaultMax = 30;
    private const int MaxCities = 1000;

    public static IEndpointRouteBuilder MapAdminQuizStats(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/quiz/stats", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var onlyWinners = QuizStatsQuery.Flag(context, "only_winners");
        var onlyStudents = QuizStatsQuery.Flag(context, "only_students");
        await using var tx = await source.BeginAsync(ct);
        var state = await QuizStatsQuery.LoadAsync(tx, ct);
        var students = onlyStudents ? await QuizAdmin.StudentsAsync(tx, ct) : null;
        var figures = QuizStats.Figures(state.Scoreboard, state.QuizDay, state.Winners, state.Participants, students, onlyWinners, MaxOf(context));
        figures["stats_as_of"] = QuizStats.AsOf(state.Timestamps);
        return Results.Json(figures, AssessmentJson.Answers.JsonObject);
    }

    /// <summary>PHP <c>intval($_GET['max'] ?? '30')</c>, below 1 gives 30; at most 1000.</summary>
    private static int MaxOf(HttpContext context)
    {
        var values = context.Request.Query["max"];
        var max = values.Count == 0 ? DefaultMax : PhpValue.IntOfText(values[^1] ?? string.Empty);
        return max < 1 ? DefaultMax : (int)Math.Min(max, MaxCities);
    }
}
