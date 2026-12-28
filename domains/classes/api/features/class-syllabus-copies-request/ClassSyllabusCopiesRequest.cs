using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassSyllabusCopiesRequest;

// Slice: POST /classes/{class_id}/syllabus-copies {syllabusId, copies, note?} -> 201 with the class's requests, as GET answers. New in this API (issue 400, SYLREQ-R1, R3 to R7).
// Order: syllabus-copies:request on the class (403), body (422, domain/CopyRequestRules.cs), a level with no active item (422), an item that is not an active one of the class's level (422), an open request
// for that item (409; the unique index decides, so two presses at once record one). Event: classes.syllabus_copies_changed.

internal static class ClassSyllabusCopiesRequestSlice
{
    public static IEndpointRouteBuilder MapClassSyllabusCopiesRequest(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/classes/{class_id}/syllabus-copies", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string class_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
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

        var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var parsed = CopyRequestRules.NewRequest(body!);
        if (!parsed.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, parsed.Error!);
        }

        var items = await CopyRequests.ItemsAsync(source, classId, ct);
        if (items.Count == 0)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "There is no syllabus material to request for this class");
        }

        var item = items.Find(i => i.Id == parsed.Value!.SyllabusId);
        if (item is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "That subject is not in this class's syllabus");
        }

        return await CopyRequests.RaiseAsync(source, clock, classId, item, parsed.Value!, caller.Token, ct)
            ? Results.Json(await CopyRequests.OfClassAsync(source, classId, ct), ClassesJson.Answers.ClassCopiesBody, statusCode: StatusCodes.Status201Created)
            : Problem.Detail(StatusCodes.Status409Conflict, "A request for that subject is already open");
    }
}
