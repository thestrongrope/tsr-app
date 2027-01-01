using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminMeetingReportOf;

// Slice: GET /admin/meetings/report/teams/{id} and /admin/meetings/report/groups/{id} -> {entry, meetings, people}: its past meetings of the last 12 months and each person's share.
// Sign-in (401); for a holder of teams:manage on its side, its coordinator (a team) or its lead (a group), and to anybody else 404 as for an unknown or closed one. Contract: spec/api.yaml.

internal static class AdminMeetingReportOfSlice
{
    public static IEndpointRouteBuilder MapAdminMeetingReportOf(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/meetings/report/teams/{id}", (string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct) =>
            HandleAsync(isGroup: false, id, context, source, permissions, clock, ct)).RequireMember(createsMember: true);
        routes.MapGet("/admin/meetings/report/groups/{id}", (string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct) =>
            HandleAsync(isGroup: true, id, context, source, permissions, clock, ct)).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        bool isGroup, string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var report = await MeetingReports.OneAsync(source, permissions, clock, caller, isGroup, AdminMembers.IdOf(id), ct);
        return report is null
            ? Problem.Detail(StatusCodes.Status404NotFound, isGroup ? "Group not found" : "Team not found")
            : Results.Json(report, AccessJson.Answers.MeetingReportOfAnswer);
    }
}
