using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportList;

// Slice: GET /saved-reports -> the saved reports this reader may open, by group and in order. Contract: spec/api.yaml.
// Order: sign-in (401), access (403). Every ready-made report has the same access rule, so a reader gets all or none; before them come the reader's own reports and those shared by others.

internal static class ReportListSlice
{
    internal sealed record Answer(IReadOnlyList<ReportShelves.Group> Groups);

    public static IEndpointRouteBuilder MapReportList(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await reports.MayReadAsync(caller, ct))
        {
            return ReportOpening.Refused(noAccess: true, invalid: null);
        }

        var groups = await ReportShelves.ListAsync(db, caller, (entry, _) => entry, withRuns: true, ct);
        return Results.Json(new Answer(groups), ReportingJson.Answers.ListAnswer);
    }
}
