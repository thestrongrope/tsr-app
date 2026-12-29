using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassSyllabusCopies;

// Slice: GET /classes/{class_id}/syllabus-copies -> what the class's teacher needs to ask for printed syllabus material, and what became of earlier requests: {defaultCopies, items, requests}, newest first.
// New in this API (issue 400, SYLREQ-R2, R9). Guard: syllabus-copies:request on the class, which only the teacher of an active class holds (403 for everyone else, a deactivated class and an unknown one).

internal static class ClassSyllabusCopiesSlice
{
    public static IEndpointRouteBuilder MapClassSyllabusCopies(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/classes/{class_id}/syllabus-copies", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string class_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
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

        return Results.Json(await CopyRequests.OfClassAsync(source, classId, ct), ClassesJson.Answers.ClassCopiesBody);
    }
}
