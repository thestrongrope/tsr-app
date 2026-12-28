using System.Globalization;
using Microsoft.AspNetCore.Http;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>The classes behind a figure of a grouped report, the same for one that is saved and one being made.</summary>
internal static class GroupRows
{
    /// <summary>With the filters of the request: the figure (422) and the group that holds the class <paramref name="id"/> (404), then its classes with that figure. Records the opening.</summary>
    public static async Task<IResult> AnswerAsync(string id, HttpContext context, Caller caller, ReportDefinition definition, ClassReports reports, ReportLimits limits, CancellationToken ct)
    {
        var (report, refused) = await ReportOpening.OpenFilteredAsync(context, reports, caller, definition, limits, ct);
        if (report is null)
        {
            return refused!;
        }

        var asked = ReportOpening.Query(context, "figure");
        var figure = definition.Columns.FirstOrDefault(c => c.Key == asked && c.OpensClasses);
        if (figure is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown figure");
        }

        // Strictly a number: anything else is no class.
        var classId = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var group = report.Lines.FirstOrDefault(l => l.Classes.Any(c => c.Id == classId));
        if (group is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "Group not found");
        }

        var rows = MadeReportRunner.ClassesBehind(group, figure, report.Data);
        if (!limits.AllowsScreen(rows.Count))
        {
            return ReportOpening.TooLarge();
        }

        var columns = FigureCatalog.Fields.Take(3).Concat(figure.Key == FigureCatalog.Classes ? [] : [figure with { OpensClasses = false }]);
        var title = group.Cells[0] as string ?? "No " + definition.Made!.GroupBy!.Label.ToLowerInvariant();
        await ReportOpening.RecordAsync(context, caller, definition, "detail", report.Data.Gender, report.By.Level, report.By.Search is not null, rows.Count, ct);
        return Results.Json(new RowsAnswer(title, figure.Label, [.. columns.Select(ColumnAnswer.Of)], [.. rows.Select(r => new DetailRow(r))]), ReportingJson.Answers.DetailAnswer);
    }
}
