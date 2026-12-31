using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;
using History = Tsr.Platform.Api.ReportHistory;

namespace Tsr.Reporting.Api.Features.ReportHistory;

// Slices: the reader's own history of runs. Contract: spec/api.yaml.
// GET /report-history?count -> {entries}, one for each report, the latest first. GET /report-history/{key}?count -> {key, title, canOpen, runs}.
// DELETE /report-history/{key} and /report-history/{key}/runs/{id} -> 204. Order: sign-in (401), reports:read (403), the entry or the run (404; only the reader's own), the count (422).

internal static class ReportHistorySlice
{
    private const string UnknownRun = "Run not found";

    public static IEndpointRouteBuilder MapReportHistory(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/report-history", ListAsync).RequireMember(createsMember: true);
        routes.MapGet("/report-history/{key}", RunsAsync).RequireMember(createsMember: true);
        routes.MapDelete("/report-history/{key}", RemoveAsync).RequireMember(createsMember: true);
        routes.MapDelete("/report-history/{key}/runs/{id}", RemoveRunAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ListAsync(HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await ReportOpening.ReaderAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        if (SavedQuestions.CountOf(ReportOpening.Query(context, "count")) is not { } count)
        {
            return BadCount();
        }

        var entries = await ReportRuns.EntriesAsync(db, reports, caller, count, forTool: false, ct);
        return Results.Json(new HistoryAnswer(entries), ReportingJson.Answers.HistoryAnswer);
    }

    private static async Task<IResult> RunsAsync(string key, HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await ReportOpening.ReaderAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        var count = SavedQuestions.CountOf(ReportOpening.Query(context, "count"));
        var runs = await ReportRuns.OfAsync(db, reports, caller, key, count ?? SavedQuestions.LatestShown, forTool: false, ct);
        if (runs is null)
        {
            return ReportOpening.UnknownReport();
        }

        return count is null ? BadCount() : Results.Json(runs, ReportingJson.Answers.RunsAnswer);
    }

    private static async Task<IResult> RemoveAsync(string key, HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await ReportOpening.ReaderAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        return await History.RemoveAsync(db, caller.UserId, key, ct) ? Results.NoContent() : ReportOpening.UnknownReport();
    }

    private static async Task<IResult> RemoveRunAsync(string key, string id, HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await ReportOpening.ReaderAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        var removed = long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var run) && await History.RemoveRunAsync(db, caller.UserId, key, run, ct);
        return removed ? Results.NoContent() : Problem.Detail(StatusCodes.Status404NotFound, UnknownRun);
    }

    private static IResult BadCount() => Problem.Detail(StatusCodes.Status422UnprocessableEntity, SavedQuestions.BadCount);
}
