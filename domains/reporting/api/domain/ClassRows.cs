using System.Globalization;
using Microsoft.AspNetCore.Http;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>What a figure of one class counts, in a ready-made report.</summary>
internal static class ClassRows
{
    /// <summary>Reads that class only, so the level, search, country and city filters do not apply: the figure <paramref name="asked"/> (422), the class in the reader's report (404), then what the figure counts.</summary>
    public static async Task<(Ran? Opened, IResult? Refusal)> OpenAsync(
        string id, string? asked, HttpContext context, Caller caller, ReportDefinition definition, ReportFilters filters, ClassReports reports, ReportLimits limits, CancellationToken ct)
    {
        // Strictly a number: anything else is no class, which 0 asks for.
        var classId = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var (report, refusal) = await ReportOpening.OpenAsync(context, reports, caller, definition, filters, limits, ct, onlyClass: classId);
        if (report is null)
        {
            return (null, refusal);
        }

        var figure = definition.Columns.FirstOrDefault(c => c.Key == asked && c.Behind is not null);
        if (figure?.Behind is not { } behind)
        {
            return (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown figure"));
        }

        var line = report.Table.Lines.FirstOrDefault(l => l.ClassId == classId);
        if (line is null)
        {
            return (null, Problem.Detail(StatusCodes.Status404NotFound, "Class not found"));
        }

        var items = ReportRunner.Behind(behind, report.Data.Items, line.ClassId);
        if (!limits.AllowsScreen(items.Count))
        {
            return (null, ReportOpening.TooLarge());
        }

        var answer = new RowsAnswer(
            line.ClassCode, figure.Label,
            [.. behind.Columns.Select(c => new ColumnAnswer(c.Key, c.Label, ColumnAnswer.KindName(KindOf(c.Field)), null, false))],
            [.. items.Select(i => new DetailRow([.. behind.Columns.Select(c => CellOf(c.Field, i))]))]);
        return (new Ran(report.Definition, report.Data, new ReportNarrowing(null, null, null, null), figure, answer), null);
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
