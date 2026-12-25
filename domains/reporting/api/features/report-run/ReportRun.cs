using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportRun;

// Slice: GET /saved-reports/{key}?gender&level&search -> the report as data: what it is, the filters in force with the reader's choices, the columns and a row per class. Contract: spec/api.yaml.
// Order: sign-in (401), the report (404), access (403), size and time (422), level (422). Anything else in the query is ignored: only the filters change a run.

internal static class ReportRunSlice
{
    internal sealed record GenderFilter(int Value, IReadOnlyList<int> Choices);

    internal sealed record LevelFilter(string? Value, IReadOnlyList<string> Choices);

    internal sealed record Filters(GenderFilter Gender, LevelFilter Level, string? Search);

    internal sealed record RunRow(int Id, IReadOnlyList<object?> Cells);

    internal sealed record Answer(
        string Key, int Version, string Title, string Description, string ScopeNote, Filters Filters, IReadOnlyList<ColumnAnswer> Columns, IReadOnlyList<RunRow> Rows);

    public static IEndpointRouteBuilder MapReportRun(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, HttpContext context, McqSyllabusDataset dataset, ReportLimits limits, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var definition = ReportCatalog.Find(key);
        if (definition is null)
        {
            return ReportOpening.UnknownReport();
        }

        var (report, refusal) = await ReportOpening.OpenFilteredAsync(context, dataset, caller, definition, limits, ct);
        if (report is null)
        {
            return refusal!;
        }

        if (!limits.AllowsScreen(report.Lines.Count, report.Data.Complete))
        {
            return ReportOpening.TooLarge();
        }

        var filters = new Filters(
            new GenderFilter(report.Data.Gender, report.Data.GenderChoices), new LevelFilter(report.Level, report.Table.Levels), report.Search);
        var answer = new Answer(
            definition.Key, definition.Version, definition.Title, definition.Description, ReportOpening.ScopeNote, filters,
            [.. definition.Columns.Select(ColumnAnswer.Of)], [.. report.Lines.Select(l => new RunRow(l.ClassId, l.Cells))]);
        await ReportOpening.RecordAsync(context, caller, definition, "view", report.Data.Gender, report.Level, report.Search is not null, report.Lines.Count, ct);
        return Results.Json(answer, ReportingJson.Answers.RunAnswer);
    }
}
