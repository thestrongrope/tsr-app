using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportList;

// Slice: GET /saved-reports -> the saved reports this reader may open, by group and in order. Contract: spec/api.yaml.
// Order: sign-in (401), access (403). Every report has the same access rule, so a reader gets all or none.

internal static class ReportListSlice
{
    internal sealed record Entry(string Key, string Title, string Description, string Layout);

    internal sealed record Group(string Title, IReadOnlyList<Entry> Reports);

    internal sealed record Answer(IReadOnlyList<Group> Groups);

    private static readonly Answer List = new(
        [.. ReportCatalog.Shelves.Select(s => new Group(s.Title, [.. s.Reports.Select(r => new Entry(r.Definition.Key, r.Name, r.Line, LayoutName(r.Definition.Layout)))]))]);

    private static string LayoutName(ReportLayout layout) => layout switch
    {
        ReportLayout.Table => "table",
        ReportLayout.Weeks => "weeks",
        _ => throw new InvalidOperationException("Unknown layout: " + layout),
    };

    public static IEndpointRouteBuilder MapReportList(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, ClassReports reports, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        return await reports.MayReadAsync(caller, ct)
            ? Results.Json(List, ReportingJson.Answers.ListAnswer)
            : ReportOpening.Refused(noAccess: true, invalid: null);
    }
}
