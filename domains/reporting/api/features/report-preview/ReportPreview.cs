using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportPreview;

// Slice: POST /saved-reports/preview?gender&level&search&country&city&from&to, body {columns, conditions, groupBy, orderBy, descending, gender, days} -> the answer of GET /saved-reports/{key} for a report being made; nothing is saved.
// POST /saved-reports/preview/rows/{id}?figure&(the same) -> the classes, with that figure, of the group that holds the class. Contract: spec/api.yaml.
// Order: sign-in (401), reports:read (403), the body (422), then as a run: dates (422), size and time (422, 503), level, country, city (422); for the rows the figure (422) and the group (404).

internal static class ReportPreviewSlice
{
    public static IEndpointRouteBuilder MapReportPreview(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/saved-reports/preview", RunAsync).RequireMember(createsMember: true);
        routes.MapPost("/saved-reports/preview/rows/{id}", RowsAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> RunAsync(HttpContext context, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, definition, refusal) = await OpenAsync(context, reports, ct);
        return definition is null ? refusal! : await ReportRunning.AnswerAsync(context, caller!, definition, reports, limits, db, ct);
    }

    private static async Task<IResult> RowsAsync(string id, HttpContext context, ClassReports reports, ReportLimits limits, CancellationToken ct)
    {
        var (caller, definition, refusal) = await OpenAsync(context, reports, ct);
        if (definition is null)
        {
            return refusal!;
        }

        var opened = await GroupRows.OpenAsync(id, ReportOpening.Query(context, "figure"), context, caller!, definition, ReportFilters.Of(context), reports, limits, ct);
        return await Ran.AnswerAsync(context, caller!, opened, ct);
    }

    private static async Task<(Caller? Caller, ReportDefinition? Definition, IResult? Refusal)> OpenAsync(HttpContext context, ClassReports reports, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, null, Problem.Unauthenticated());
        }

        if (!await reports.MayReadAsync(caller, ct))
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
            ? (caller, ReportFinder.DefinitionOf("preview", 1, "Preview", "A report being made; it is not saved.", made.Value!), null)
            : (null, null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, made.Error!));
    }
}
