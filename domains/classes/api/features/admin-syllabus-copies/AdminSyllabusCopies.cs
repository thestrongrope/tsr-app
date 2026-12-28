using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminSyllabusCopies;

// Slice: GET /admin/syllabus-copies?status= -> {requests, complete}: the hard copy requests of the classes the caller handles, open first, then newest first. New in this API (issue 400, SYLREQ-R11, R14, R17).
// Guard: syllabus-copies:manage for every class or for the assigned ones (403 without it; a holder with no assigned class gets an empty list). status: open, fulfilled, declined or cancelled (422 otherwise).
// Bound: 1000 requests; complete is false when there are more.

internal static class AdminSyllabusCopiesSlice
{
    internal sealed record Body(IReadOnlyList<CopyRequests.CopyRequest> Requests, bool Complete);

    public static IEndpointRouteBuilder MapAdminSyllabusCopies(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/syllabus-copies", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var reach = await permissions.ReachAsync(caller, CopyRequests.ManageAction, ct);
        if (!CopyRequests.Handles(reach))
        {
            return Refusals.NotPermitted();
        }

        var status = context.Request.Query["status"].ToString();
        if (!CopyRequestRules.IsFilter(status))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "status must be open, fulfilled, declined or cancelled");
        }

        var requests = await CopyRequests.InReachAsync(source, reach, status, ct);
        return Results.Json(new Body([.. requests.Take(CopyRequests.MaxRows)], requests.Count <= CopyRequests.MaxRows), ClassesJson.Answers.CopiesDeskBody);
    }
}
