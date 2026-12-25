using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportDownload;

// Slice: GET /saved-reports/{key}/download?format=xlsx|pdf&gender&level&search -> the screen's classes as a file; the Excel file adds "Standard MCQs", a row per MCQ of those classes with the 16 columns
// of MCQ_adherence.csv. Contract: spec/api.yaml. Order: format (422, before the sign-in), sign-in (401), the report (404), access (403), size and time (422), level (422).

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
        string key, HttpContext context, McqSyllabusDataset dataset, ReportExport export, ReportLimits limits, CancellationToken ct)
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

        var mcqs = report.Data.Rows.ToLookup(r => r.ClassId);
        var withMcqs = format == ReportFormat.Xlsx;
        var rows = report.Lines.Count + (withMcqs ? report.Lines.Sum(l => mcqs[l.ClassId].Count()) : 0);
        if (!limits.AllowsFile(rows, report.Data.Complete))
        {
            return ReportOpening.TooLarge();
        }

        List<ReportSection> sections = [Classes(definition, report)];
        if (withMcqs)
        {
            sections.Add(new ReportSection("Standard MCQs", McqHeaders, [.. report.Lines.SelectMany(l => mcqs[l.ClassId].Select(m => McqRow(definition, l, m)))]));
        }

        var file = await export.DownloadAsync(format, definition.Title, sections, definition.Title.Replace(' ', '-'), ct);
        // The renderer was down: an answer, but not a run.
        if (file is not IStatusCodeHttpResult { StatusCode: >= StatusCodes.Status400BadRequest })
        {
            var kind = withMcqs ? "xlsx" : "pdf";
            await ReportOpening.RecordAsync(context, caller, definition, kind, report.Data.Gender, report.Level, report.Search is not null, rows, ct);
        }

        return file;
    }

    // The classes as on screen, under the scope note and the filters in force.
    private static ReportSection Classes(ReportDefinition definition, FilteredReport report)
    {
        var gender = report.Data.Gender == 2 ? "ladies" : "gents";
        var heading = $"{ReportOpening.ScopeNote}. Gender: {gender}. Level: {report.Level ?? "all"}. Search: {report.Search ?? "none"}";
        return new ReportSection(
            heading, [.. definition.Columns.Select(c => c.Label)], [.. report.Lines.Select(l => (IReadOnlyList<object?>)[.. l.Cells.Select(FileCell)])]);
    }

    private static IReadOnlyList<object?> McqRow(ReportDefinition definition, ReportLine line, McqSyllabusRow mcq)
    {
        var figures = definition.Columns.Zip(line.Cells).Where(c => c.First.Value is not FieldValue).Select(c => FileCell(c.Second));
        var publishedAt = mcq.PublishedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return [line.ClassCode, line.Level, line.Teacher, line.Location, .. figures, mcq.McqCode, mcq.Topic, mcq.Subject, mcq.Lesson, mcq.McqName, mcq.Status, publishedAt];
    }

    // The export writes a double as a number; a PhpFloat would be written as text.
    private static object? FileCell(object? cell) => cell is PhpFloat number ? number.Value : cell;
}
