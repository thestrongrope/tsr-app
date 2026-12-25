using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportDetail;

// Slice: GET /saved-reports/{key}/rows/{id}?figure&gender -> {title: the class code, figure: the column's label, columns, rows}: the MCQs that figure of that class counts. Contract: spec/api.yaml.
// Order: sign-in (401), the report (404), access (403), size and time (422), figure (422), the class in the reader's report (404). The level and search filters do not apply: they choose classes, not MCQs.

internal static class ReportDetailSlice
{
    internal sealed record DetailRow(IReadOnlyList<object?> Cells);

    internal sealed record Answer(string Title, string Figure, IReadOnlyList<ColumnAnswer> Columns, IReadOnlyList<DetailRow> Rows);

    public static IEndpointRouteBuilder MapReportDetail(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}/rows/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, string id, HttpContext context, McqSyllabusDataset dataset, ReportLimits limits, CancellationToken ct)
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

        var (report, refusal) = await ReportOpening.OpenAsync(context, dataset, caller, definition, limits, ct);
        if (report is null)
        {
            return refusal!;
        }

        var asked = ReportOpening.Query(context, "figure");
        var figure = definition.Columns.FirstOrDefault(c => c.Key == asked && c.Statuses.Count > 0);
        if (figure is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown figure");
        }

        // Strictly a number: anything else is no class of the report.
        var line = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var classId)
            ? report.Table.Lines.FirstOrDefault(l => l.ClassId == classId)
            : null;
        if (line is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "Class not found");
        }

        var mcqs = ReportRunner.Behind(figure, report.Data.Rows, line.ClassId);
        if (!limits.AllowsScreen(mcqs.Count, report.Data.Complete))
        {
            return ReportOpening.TooLarge();
        }

        var answer = new Answer(
            line.ClassCode, figure.Label,
            [.. definition.DetailColumns.Select(c => new ColumnAnswer(c.Key, c.Label, ColumnAnswer.KindName(ColumnKind.Text), null, false))],
            [.. mcqs.Select(m => new DetailRow([.. definition.DetailColumns.Select(c => CellOf(c.Field, m))]))]);
        await ReportOpening.RecordAsync(context, caller, definition, "detail", report.Data.Gender, level: null, searched: false, mcqs.Count, ct);
        return Results.Json(answer, ReportingJson.Answers.DetailAnswer);
    }

    private static string CellOf(McqField field, McqSyllabusRow mcq) => field switch
    {
        McqField.Topic => mcq.Topic,
        McqField.Subject => mcq.Subject,
        McqField.Lesson => mcq.Lesson,
        McqField.Name => mcq.McqName,
        McqField.Status => Word(mcq.Status),
        _ => throw new InvalidOperationException("Unknown MCQ field: " + field),
    };

    private static string Word(string status) => status switch
    {
        "conducted" => "Conducted",
        "pending" => "Pending",
        _ => "Skipped",
    };
}
