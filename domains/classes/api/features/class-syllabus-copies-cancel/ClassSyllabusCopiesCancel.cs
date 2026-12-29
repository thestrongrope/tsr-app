using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassSyllabusCopiesCancel;

// Slice: POST /classes/{class_id}/syllabus-copies/{request_id}/cancel -> the class's teacher takes back an open request; answers as GET. New in this API (issue 400, SYLREQ-R10, R13).
// Order: syllabus-copies:request on the class (403), the request is one of this class (404), it is still open (409). Event: classes.syllabus_copies_changed.

internal static class ClassSyllabusCopiesCancelSlice
{
    public static IEndpointRouteBuilder MapClassSyllabusCopiesCancel(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/classes/{class_id}/syllabus-copies/{request_id}/cancel", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string class_id, string request_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var classId = ClassGuards.TokenOf(class_id);
        if (!await permissions.CanAsync(caller, CopyRequests.RequestAction, AccessTarget.ForClass(classId), ct))
        {
            return Refusals.NotPermitted();
        }

        var requestId = ClassGuards.TokenOf(request_id);
        if (await CopyRequests.ClassOfAsync(source, requestId, ct) != classId)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, CopyRequests.NotFound);
        }

        return await CopyRequests.CloseAsync(source, clock, requestId, new CopyRequestRules.CloseInput(CopyRequestRules.Cancelled, null), caller.Token, ct)
            ? Results.Json(await CopyRequests.OfClassAsync(source, classId, ct), ClassesJson.Answers.ClassCopiesBody)
            : Problem.Detail(StatusCodes.Status409Conflict, CopyRequests.NoLongerOpen);
    }
}
