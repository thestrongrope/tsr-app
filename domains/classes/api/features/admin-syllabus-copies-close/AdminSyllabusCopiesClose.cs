using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminSyllabusCopiesClose;

// Slice: POST /admin/syllabus-copies/{request_id}/close {status, note?} -> {id, status}: marks an open request fulfilled or declined. New in this API (issue 400, SYLREQ-R12 to R14, R17).
// Order: syllabus-copies:manage at all (403), the request exists (404), its class is in the caller's reach (403), body (422, domain/CopyRequestRules.cs), it is still open (409: the first outcome is kept).
// A holder for every class also closes the request of a deactivated class. Event: classes.syllabus_copies_changed.

internal static class AdminSyllabusCopiesCloseSlice
{
    internal sealed record Closed(int Id, string Status);

    public static IEndpointRouteBuilder MapAdminSyllabusCopiesClose(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/syllabus-copies/{request_id}/close", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string request_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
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

        var requestId = ClassGuards.TokenOf(request_id);
        if (await CopyRequests.ClassOfAsync(source, requestId, ct) is not int classId)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, CopyRequests.NotFound);
        }

        if (!CopyRequests.Reaches(reach, classId))
        {
            return Refusals.NotPermitted();
        }

        var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var parsed = CopyRequestRules.Closing(body!);
        if (!parsed.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, parsed.Error!);
        }

        return await CopyRequests.CloseAsync(source, clock, requestId, parsed.Value!, caller.Token, ct)
            ? Results.Json(new Closed(requestId, parsed.Value!.Status), ClassesJson.Answers.CopiesClosed)
            : Problem.Detail(StatusCodes.Status409Conflict, CopyRequests.NoLongerOpen);
    }
}
