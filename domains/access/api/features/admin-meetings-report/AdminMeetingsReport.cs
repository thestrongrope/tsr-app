using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminMeetingsReport;

// Slice: GET /admin/meetings/report -> {genders, entries}: every open team and group of the sides the caller reaches, the longest overdue first. Sign-in (401), teams:manage (403). Contract: spec/api.yaml.

internal static class AdminMeetingsReportSlice
{
    public static IEndpointRouteBuilder MapAdminMeetingsReport(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/meetings/report", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        return refusal is not null
            ? refusal.ToResult()
            : Results.Json(await MeetingReports.ListAsync(source, clock, genders!, ct), AccessJson.Answers.MeetingReportAnswer);
    }
}
