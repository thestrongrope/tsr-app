using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportPreview;

// Slice: POST /saved-reports/preview?gender&level&search&country&city&from&to, body {columns, conditions, groupBy, orderBy, descending} -> the answer of GET /saved-reports/{key} for a report being made; nothing is saved.
// POST /saved-reports/preview/rows/{id}?figure&(the same) -> the classes, with that figure, of the group that holds the class. Contract: spec/api.yaml.
// Order: sign-in (401), saved-reports:create (403), the body (422), then as a run: access (403), dates (422), size and time (422, 503), level, country, city (422); for the rows the figure (422) and the group (404).

internal static class ReportPreviewSlice
{
    private const string MakeReports = "saved-reports:create";

    public static IEndpointRouteBuilder MapReportPreview(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/saved-reports/preview", RunAsync).RequireMember(createsMember: true);
        routes.MapPost("/saved-reports/preview/rows/{id}", RowsAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> RunAsync(HttpContext context, Permissions permissions, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, definition, refusal) = await OpenAsync(context, permissions, ct);
        return definition is null ? refusal! : await ReportRunning.AnswerAsync(context, caller!, definition, reports, limits, db, ct);
    }

    private static async Task<IResult> RowsAsync(string id, HttpContext context, Permissions permissions, ClassReports reports, ReportLimits limits, CancellationToken ct)
    {
        var (caller, definition, refusal) = await OpenAsync(context, permissions, ct);
        if (definition is null)
        {
            return refusal!;
        }

        var (report, refused) = await ReportOpening.OpenFilteredAsync(context, reports, caller!, definition, limits, ct);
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
        await ReportOpening.RecordAsync(context, caller!, definition, "detail", report.Data.Gender, report.By.Level, report.By.Search is not null, rows.Count, ct);
        return Results.Json(new RowsAnswer(title, figure.Label, [.. columns.Select(ColumnAnswer.Of)], [.. rows.Select(r => new DetailRow(r))]), ReportingJson.Answers.DetailAnswer);
    }

    private static async Task<(Caller? Caller, ReportDefinition? Definition, IResult? Refusal)> OpenAsync(HttpContext context, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, null, Problem.Unauthenticated());
        }

        if (!await permissions.CanAsync(caller, MakeReports, AccessTarget.None, ct))
        {
            return (null, null, ReportOpening.Refused(noAccess: true, invalid: null));
        }

        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (body is null)
        {
            return (null, null, badBody);
        }

        var made = MadeReport.Parse(body);
        return made.IsSuccess
            ? (caller, Of(made.Value!), null)
            : (null, null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, made.Error!));
    }

    private static ReportDefinition Of(MadeReport made) => new(
        "preview", 1, "Preview", "A report being made; it is not saved.", ClassReportSource.Figures, PeriodKind.Last28Days, made.Columns, Order: null, Made: made);
}
