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

        var (asked, filters) = (ReportOpening.Query(context, "figure"), ReportFilters.Of(context));
        var opened = definition.Made is null
            ? await ClassRows.OpenAsync(id, asked, context, caller, definition, filters, reports, limits, ct)
            : await GroupRows.OpenAsync(id, asked, context, caller, definition, filters, reports, limits, ct);
        return await Ran.AnswerAsync(context, caller, opened, ct);
    }
}
