using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportDownload;

// Slice: GET /saved-reports/{key}/download?format=xlsx|pdf&gender&level&search&country&city&from&to -> the screen's classes as a file; the MCQ adherence report's Excel file adds "Standard MCQs", a row per MCQ of those classes with the 16 columns
// of MCQ_adherence.csv. Contract: spec/api.yaml. Order: format (422, before the sign-in), sign-in (401), the report (404), access (403), dates (422), size and time (422), level, country, city (422).

internal static class ReportDownloadSlice
{
    private static readonly string[] McqHeaders =
    [
        "Class Code", "Level", "Teacher", "Location", "Expected", "Conducted", "Pending", "Skipped", "Adherence %", "MCQ Code", "Topic", "Subject", "Lesson", "MCQ Name", "Status", "Published At",
    ];

    public static IEndpointRouteBuilder MapReportDownload(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}/download", HandleAsync).RequireMember(createsMember: true, precheck: ReportExport.FormatRefusal);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string key, HttpContext context, ClassReports reports, ReportExport export, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!ReportExport.TryGetFormat(context, out var format))
        {
            return ReportExport.FormatRefusal(context)!;
        }

        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (definition, _, unknown) = await ReportFinder.FindAsync(db, caller, key, ct);
        if (definition is null)
        {
            return unknown!;
        }

        var (report, refusal) = await ReportOpening.OpenFilteredAsync(context, reports, caller, definition, ReportFilters.Of(context), limits, ct);
        if (report is null)
        {
            return refusal!;
        }

        var mcqs = report.Data.Items.ToLookup(i => i.ClassId);
        var withMcqs = format == ReportFormat.Xlsx && definition.Source == ClassReportSource.McqSyllabus;
        var rows = report.Lines.Count + (withMcqs ? report.Lines.Sum(l => mcqs[l.ClassId].Count()) : 0);
        if (!limits.AllowsFile(rows))
        {
            return ReportOpening.TooLarge();
        }

        List<ReportSection> sections = [Classes(report)];
        if (withMcqs)
        {
            sections.Add(new ReportSection("Standard MCQs", McqHeaders, [.. report.Lines.SelectMany(l => mcqs[l.ClassId].Select(m => McqRow(definition, l, m)))]));
        }

        var file = await export.DownloadAsync(format, definition.Title, sections, definition.Title.Replace(' ', '-'), ct);
        // The renderer was down: an answer, but not a run.
        if (file is not IStatusCodeHttpResult { StatusCode: >= StatusCodes.Status400BadRequest })
        {
            var kind = format == ReportFormat.Xlsx ? "xlsx" : "pdf";
            await ReportOpening.RecordAsync(context, caller, definition, kind, report.Data.Gender, report.By.Level, report.By.Search is not null, rows, ct);
        }

        return file;
    }

    // The classes as on screen, under the scope note and the filters in force.
    private static ReportSection Classes(FilteredReport report)
    {
        var gender = report.Data.Gender == 2 ? "ladies" : "gents";
        var by = report.By;
        var heading = $"{report.Definition.ScopeNote}. Gender: {gender}. Level: {by.Level ?? "all"}. Search: {by.Search ?? "none"}. Country: {by.Country ?? "all"}. City: {by.City ?? "all"}";
        if (report.Data is { From: { } from, To: { } to })
        {
            heading += $". Period: {ReportRunner.Day(from)} to {ReportRunner.Day(to)}";
        }

        return new ReportSection(
            heading, [.. report.Definition.Columns.Select(c => c.Label)],
            [.. report.Lines.Select(l => (IReadOnlyList<object?>)[.. report.Definition.Columns.Zip(l.Cells, (c, cell) => c.Kind == ColumnKind.Week ? WeekWord(cell) : FileCell(cell))])]);
    }

    // The words of the weekly report's own file.
    private static string WeekWord(object? held) => held switch
    {
        null => "Not filled",
        0 => "Not Conducted",
        1 => "Conducted",
        _ => string.Create(CultureInfo.InvariantCulture, $"Conducted ({held})"),
    };

    private static IReadOnlyList<object?> McqRow(ReportDefinition definition, ReportLine line, ReportItem item)
    {
        var mcq = item.Mcq!;
        var figures = definition.Columns.Zip(line.Cells).Where(c => c.First.Value is not FieldValue).Select(c => FileCell(c.Second));
        var publishedAt = mcq.PublishedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return [line.ClassCode, line.Level, line.Teacher, line.Location, .. figures, mcq.Code, mcq.Topic, mcq.Subject, mcq.Lesson, mcq.Name, item.Status, publishedAt];
    }

    // The export writes a double as a number; a PhpFloat would be written as text.
    private static object? FileCell(object? cell) => cell is PhpFloat number ? number.Value : cell;
}
