using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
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

    // Never a number or a teacher's token.
    internal sealed record RowMessage(bool CanOpen, string? OpenedBy, string? OpenedAt);

    // A report without messages leaves it out.
    internal sealed record RunRow(
        int Id, IReadOnlyList<object?> Cells,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowMessage? Message);

    internal sealed record Answer(
        string Key, int Version, string Title, string Description, string ScopeNote, Filters Filters, IReadOnlyList<ColumnAnswer> Columns, IReadOnlyList<RunRow> Rows);

    public static IEndpointRouteBuilder MapReportRun(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, HttpContext context, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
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

        if (!limits.AllowsScreen(definition, report.Lines.Count))
        {
            return ReportOpening.TooLarge();
        }

        var by = report.By;
        var (rows, outOfTime) = await ReportOpening.InTimeAsync<IReadOnlyList<RunRow>>(
            context, definition, limits, async within => (await RowsAsync(db, definition, report.Lines, within), null), ct);
        if (rows is null)
        {
            return outOfTime!;
        }

        var filters = new Filters(
            new GenderFilter(report.Data.Gender, report.Data.GenderChoices), new LevelFilter(by.Level, report.Table.Levels), by.Search,
            new PlaceFilter(by.Country, report.Table.Countries), new PlaceFilter(by.City, report.Table.Cities), PeriodOf(definition, report.Data));
        var answer = new Answer(
            definition.Key, definition.Version, definition.Title, definition.Description, ReportOpening.ScopeNote, filters,
            [.. report.Definition.Columns.Select(ColumnAnswer.Of)], rows);
        await ReportOpening.RecordAsync(context, caller, definition, "view", report.Data.Gender, by.Level, by.Search is not null, report.Lines.Count, ct);
        return Results.Json(answer, ReportingJson.Answers.RunAnswer);
    }

    private static async Task<IReadOnlyList<RunRow>> RowsAsync(NpgsqlDataSource db, ReportDefinition definition, IReadOnlyList<ReportLine> lines, CancellationToken ct)
    {
        if (!definition.HasMessage)
        {
            return [.. lines.Select(l => new RunRow(l.ClassId, l.Cells, null))];
        }

        var teachers = lines.Where(l => l.TeacherToken is not null).ToDictionary(l => l.ClassId, l => l.TeacherToken!.Value);
        var opened = await ReportMessages.LastOpenedAsync(db, definition.Key, teachers, ct);
        return [.. lines.Select(l =>
        {
            var last = opened.GetValueOrDefault(l.ClassId);
            return new RunRow(l.ClassId, l.Cells, new RowMessage(l.CanMessage, last?.By, last is null ? null : Stamp(last.At)));
        })];
    }

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static PeriodFilter? PeriodOf(ReportDefinition definition, ClassReportData data) =>
        data is { From: { } from, To: { } to } ? new(ReportRunner.Day(from), ReportRunner.Day(to), definition.PeriodCanChange) : null;
}
