using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportRun;

// Slice: GET /saved-reports/{key}?gender&level&search&country&city&from&to -> the report as data: what it is, the filters in force with the reader's choices, the columns and a row per class. Contract: spec/api.yaml.
// Order: sign-in (401), the report (404; 422 when a made one uses a figure there no longer is), access (403), dates (422), size and time (422), level, country, city (422). Anything else in the query is ignored: only the filters change a run.

internal static class ReportRunSlice
{
    public static IEndpointRouteBuilder MapReportRun(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/{key}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (definition, saved, refusal) = await ReportFinder.FindAsync(db, caller, key, ct);
        if (definition is null)
        {
            return refusal!;
        }

        var makers = await ReportMakers.OfAsync(permissions, caller, ct);
        var made = saved is null
            ? null
            : new ReportRunning.MadeBy(saved.By, saved.MakerId == caller.UserId, saved.Shared, ReportMakers.MayChange(saved, caller), makers.MayRemove(saved, caller));

        return await ReportRunning.AnswerAsync(
            context, caller, definition, reports, limits, db, ct, made, saved is not null || ReportFinder.IsAsked(key) || ReportCopies.Of(key) is not null);
    }
}
