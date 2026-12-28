using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportDetail;

// Slice: GET /saved-reports/{key}/rows/{id}?figure&gender -> {title: the class code, figure: the column's label, columns, rows}: what that figure of that class counts. Contract: spec/api.yaml.
// Order: sign-in (401), the report (404), access (403), dates (422), size and time (422), figure (422), the class in the reader's report (404). Only that class is read; the level, search, country and city filters do not apply.
// A made report opens the classes of a group instead, with the filters (GroupRows).

internal static class ReportDetailSlice
{
    public static IEndpointRouteBuilder MapReportDetail(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}/rows/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, string id, HttpContext context, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
    {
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

        if (definition.Made is not null)
        {
            return await GroupRows.AnswerAsync(id, context, caller, definition, reports, limits, ct);
        }

        // Strictly a number: anything else is no class, which 0 asks for.
        var classId = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var (report, refusal) = await ReportOpening.OpenAsync(context, reports, caller, definition, limits, ct, onlyClass: classId);
        if (report is null)
        {
            return refusal!;
        }

        var asked = ReportOpening.Query(context, "figure");
        var figure = definition.Columns.FirstOrDefault(c => c.Key == asked && c.Behind is not null);
        if (figure?.Behind is not { } behind)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown figure");
        }

        var line = report.Table.Lines.FirstOrDefault(l => l.ClassId == classId);
        if (line is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "Class not found");
        }

        var items = ReportRunner.Behind(behind, report.Data.Items, line.ClassId);
        if (!limits.AllowsScreen(items.Count))
        {
            return ReportOpening.TooLarge();
        }

        var answer = new RowsAnswer(
            line.ClassCode, figure.Label,
            [.. behind.Columns.Select(c => new ColumnAnswer(c.Key, c.Label, ColumnAnswer.KindName(KindOf(c.Field)), null, false))],
            [.. items.Select(i => new DetailRow([.. behind.Columns.Select(c => CellOf(c.Field, i))]))]);
        await ReportOpening.RecordAsync(context, caller, definition, "detail", report.Data.Gender, level: null, searched: false, items.Count, ct);
        return Results.Json(answer, ReportingJson.Answers.DetailAnswer);
    }

    private static ColumnKind KindOf(DetailField field) => field switch
    {
        DetailField.Date or DetailField.Until or DetailField.HeldOn => ColumnKind.Date,
        DetailField.Days or DetailField.Present or DetailField.Marked or DetailField.Minutes => ColumnKind.Number,
        _ => ColumnKind.Text,
    };

    // A column only names fields that its statuses' items carry.
    private static object? CellOf(DetailField field, ReportItem item) => field switch
    {
        DetailField.Topic => item.Mcq!.Topic,
        DetailField.McqSubject => item.Mcq!.Subject,
        DetailField.Lesson => item.Mcq!.Lesson,
        DetailField.Name => item.Mcq!.Name,
        DetailField.Status => Word(item.Status),
        DetailField.Date => ReportRunner.Day(item.Date!.Value),
        DetailField.Until => ReportRunner.Day(item.Until!.Value),
        DetailField.Days => item.Days!.Value,
        DetailField.Subject => item.Subject,
        DetailField.Present => item.Present,
        DetailField.Marked => item.Marked,
        DetailField.Reason => string.IsNullOrWhiteSpace(item.Reason) ? null : item.Reason,
        DetailField.Minutes => item.Minutes,
        DetailField.Quran => item.Quran,
        DetailField.HeldOn => ReportRunner.Day(item.HeldOn!.Value),
        _ => throw new InvalidOperationException("Unknown detail field: " + field),
    };

    private static string Word(string status) => status switch
    {
        "conducted" => "Conducted",
        "pending" => "Pending",
        "skipped" => "Skipped",
        "held" => "Held",
        "notHeld" => "Not held",
        _ => throw new InvalidOperationException("Unknown status: " + status),
    };
}
