using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Microsoft.Extensions.Configuration;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassUpdate;

// Slice: PUT /classes/{class_id} -> edit a class's details, teacher, tags and schedule; answers with the manage payload (domain/ManagePayload.cs). Contract: spec/api.yaml.
// PHP: routes/class_manage.php route_class_update (:475), api_manage_class_input, ClassesModel::update. Order: active complete class (404), classes:update on it (403, "manage this class"), body (422), then 422s:
// languageId, startedOn, format, address/city/country/location (<= 300 characters, trimmed, blank is null), teacher, tags, schedules. Level, gender, code, name, link, status and extra_students are not edited.
// Writes: classes (started_on, language_id, location, format, address, city, country, teacher, updated_by; no updated_at, as PHP), the tag diff, the schedule and topic diff (ScheduleWriter.ApplyAsync).
// Deviation: PHP runs the schedule diff outside the transaction of the class and tags; here it is one transaction. A NUL byte in a text field is a 422 (PostgreSQL text cannot hold it; PHP stores it).
// Event: classes.class_updated (outbox). The admin_access_log row PHP writes is platform's published command, called after the permission check and before the body is read (PHP api_log_admin_action).

internal static class ClassUpdateSlice
{
    public static IEndpointRouteBuilder MapClassUpdate(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/classes/{class_id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string class_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, IConfiguration configuration, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var head = await ClassGuards.FindActiveClassAsync(source, ClassGuards.IdOf(class_id), ct);
        if (head is null)
        {
            return Refusals.ClassNotFound();
        }

        if (!await permissions.CanAsync(caller, "classes:update", AccessTarget.ForClass(head.Id), ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to manage this class");
        }

        await ClassGuards.LogAdminAccessAsync(context, permissions, caller, ct);
        var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using (var tx = await source.BeginAsync(ct))
        {
            var changes = await ClassWrites.ParseUpdateAsync(tx, body!, head, ct);
            if (!changes.IsSuccess)
            {
                return Problem.Detail(StatusCodes.Status422UnprocessableEntity, changes.Error!);
            }

            await ClassWrites.UpdateAsync(tx, clock, head.Id, changes.Value!, caller.Token, ct);
            await tx.CommitAsync(ct);
        }

        return Results.Json(await ManagePayload.BuildAsync(source, permissions, configuration, caller, head.Id, ct), ClassesJson.Answers.Answer);
    }
}
