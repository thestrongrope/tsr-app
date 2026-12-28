using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportList;

// Slice: GET /saved-reports -> the saved reports this reader may open, by group and in order. Contract: spec/api.yaml.
// Order: sign-in (401), access (403). Every ready-made report has the same access rule, so a reader gets all or none; before them come the reader's own reports and those shared by others.

internal static class ReportListSlice
{
    internal sealed record Entry(string Key, string Title, string Description, string Layout);

    internal sealed record Group(string Title, IReadOnlyList<Entry> Reports);

    internal sealed record Answer(IReadOnlyList<Group> Groups);

    private static readonly IReadOnlyList<Group> Ready =
        [.. ReportCatalog.Shelves.Select(s => new Group(s.Title, [.. s.Reports.Select(r => new Entry(r.Definition.Key, r.Name, r.Line, LayoutName(r.Definition.Layout)))]))];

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

        var saved = (await MadeReports.ListAsync(db, caller.UserId, ct)).ToLookup(r => r.MakerId == caller.UserId);
        List<Group> made = [Made("My reports", saved[true], caller), Made("Shared by staff", saved[false], caller)];
        return Results.Json(new Answer([.. made.Where(g => g.Reports.Count > 0), .. Ready]), ReportingJson.Answers.ListAnswer);
    }

    private static Group Made(string title, IEnumerable<MadeReportSaved> reports, Caller caller) =>
        new(title, [.. reports.Select(r => new Entry(ReportFinder.KeyOf(r.Id), r.Title, ReportFinder.MakerOf(r, caller), LayoutName(ReportLayout.Table)))]);
}
