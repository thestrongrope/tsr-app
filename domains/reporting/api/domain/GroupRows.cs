using System.Globalization;
using Microsoft.AspNetCore.Http;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>The classes behind a figure of a grouped report, the same for one that is saved and one being made.</summary>
internal static class GroupRows
{
    /// <summary>With these filters: the figure <paramref name="asked"/> (422) and the group that holds the class <paramref name="id"/> (404), then its classes with that figure.</summary>
    public static async Task<(Ran? Opened, IResult? Refusal)> OpenAsync(
        string id, string? asked, HttpContext context, Caller caller, ReportDefinition definition, ReportFilters filters, ClassReports reports, ReportLimits limits, CancellationToken ct)
    {
        var (report, refused) = await ReportOpening.OpenFilteredAsync(context, reports, caller, definition, filters, limits, ct);
        if (report is null)
        {
            return (null, refused);
        }

        var figure = definition.Columns.FirstOrDefault(c => c.Key == asked && c.OpensClasses);
        if (figure is null)
        {
            return (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown figure"));
        }

        // Strictly a number: anything else is no class.
        var classId = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var group = report.Lines.FirstOrDefault(l => l.Classes.Any(c => c.Id == classId));
        if (group is null)
        {
            return (null, Problem.Detail(StatusCodes.Status404NotFound, "Group not found"));
        }

        var rows = MadeReportRunner.ClassesBehind(group, figure, report.Data);
        if (!limits.AllowsScreen(rows.Count))
        {
            return (null, ReportOpening.TooLarge());
        }

        var columns = FigureCatalog.Fields.Take(3).Concat(figure.Key == FigureCatalog.Classes ? [] : [figure with { OpensClasses = false }]);
        var title = group.Cells[0] as string ?? "No " + definition.Made!.GroupBy!.Label.ToLowerInvariant();
        var answer = new RowsAnswer(title, figure.Label, [.. columns.Select(ColumnAnswer.Of)], [.. rows.Select(r => new DetailRow(r))]);
        return (new Ran(report.Definition, report.Data, report.By, figure, answer), null);
    }
}
