using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportRun;

// Slice: GET /saved-reports/{key}?gender&level&search&country&city&from&to -> the report as data: what it is, the filters in force with the reader's choices, the columns and a row per class. Contract: spec/api.yaml.
// Order: sign-in (401), the report (404), access (403), dates (422), size and time (422), level, country, city (422). Anything else in the query is ignored: only the filters change a run.

internal static class ReportRunSlice
{
    internal sealed record GenderFilter(int Value, IReadOnlyList<int> Choices);

    internal sealed record LevelFilter(string? Value, IReadOnlyList<string> Choices);

    internal sealed record PlaceFilter(string? Value, IReadOnlyList<string> Choices);

    internal sealed record PeriodFilter(string From, string To, bool CanChange);

    // A report without a period leaves it out; the other filters are written when null.
    internal sealed record Filters(
        GenderFilter Gender, LevelFilter Level, string? Search, PlaceFilter Country, PlaceFilter City,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PeriodFilter? Period);

    internal sealed record RunRow(int Id, IReadOnlyList<object?> Cells);

    internal sealed record Answer(
        string Key, int Version, string Title, string Description, string ScopeNote, Filters Filters, IReadOnlyList<ColumnAnswer> Columns, IReadOnlyList<RunRow> Rows);

    public static IEndpointRouteBuilder MapReportRun(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, HttpContext context, ClassReports reports, ReportLimits limits, CancellationToken ct)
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

        var (report, refusal) = await ReportOpening.OpenFilteredAsync(context, reports, caller, definition, limits, ct);
        if (report is null)
        {
            return refusal!;
        }

        if (!limits.AllowsScreen(report.Lines.Count))
        {
            return ReportOpening.TooLarge();
        }

        var by = report.By;
        var filters = new Filters(
            new GenderFilter(report.Data.Gender, report.Data.GenderChoices), new LevelFilter(by.Level, report.Table.Levels), by.Search,
            new PlaceFilter(by.Country, report.Table.Countries), new PlaceFilter(by.City, report.Table.Cities), PeriodOf(definition, report.Data));
        var answer = new Answer(
            definition.Key, definition.Version, definition.Title, definition.Description, ReportOpening.ScopeNote, filters,
            [.. definition.Columns.Select(ColumnAnswer.Of)], [.. report.Lines.Select(l => new RunRow(l.ClassId, l.Cells))]);
        await ReportOpening.RecordAsync(context, caller, definition, "view", report.Data.Gender, by.Level, by.Search is not null, report.Lines.Count, ct);
        return Results.Json(answer, ReportingJson.Answers.RunAnswer);
    }

    private static PeriodFilter? PeriodOf(ReportDefinition definition, ClassReportData data) =>
        data is { From: { } from, To: { } to } ? new(ReportRunner.Day(from), ReportRunner.Day(to), definition.Period == PeriodKind.Last28Days) : null;
}
