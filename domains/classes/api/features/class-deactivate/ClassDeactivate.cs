using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassDeactivate;

// Slice: POST /classes/{class_id}/deactivate {type, effectiveDate, reason} -> retire a class; answers {deactivated, classId, auditId}. Contract: spec/api.yaml.
// PHP: routes/deactivated_classes.php route_class_deactivate, ClassesModel::deactivate. Order: deactivated-classes:manage with NO target (403 "You do not have permission to do that"; PHP never looks the class up first),
// the body (a field that is not text counts as ''), then 422s in PHP's order (type, date, reason; domain/DeactivationRules.cs), then the class by the (int) id: 404 "Class #<id> not found", 409 "Class #<id> is not active
// (status=<s>)". One transaction: the class gets status I, comments = reason, completed_on or shutdown_on = the date (the other null), updated_by/updated_at and deleted_by/deleted_at; every active enrolment row gets
// removed_at now, removed_by, status I and "Class deactivated: <reason>" (mcq_admin untouched); the class's live schedules and their live topic rows get deleted_at/deleted_by; one class_audit_log row (action deactivated,
// details JSON {type, effective_date, reason}). Untouched: tags, access grants, quizzes, scheduled notifications. No admin_access_log row (PHP's route writes none).
// Deviations: a student removal reason is cut to 300 bytes on a character boundary (PHP cuts bytes); a reason with a NUL character is 422 (PostgreSQL cannot store it); a deactivation that loses a race with another is 409.
// Event: classes.class_deactivated (outbox, same transaction); PHP's search touches are not sent. The deactivated cohort's re-homing by transfer is unreachable: transfer needs an active source class.

internal static class ClassDeactivateSlice
{
    public static IEndpointRouteBuilder MapClassDeactivate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/classes/{class_id}/deactivate", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string class_id,
        HttpContext context,
        NpgsqlDataSource source,
        Permissions permissions,
        TimeProvider clock,
        CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "deactivated-classes:manage", AccessTarget.None, ct))
        {
            return Refusals.NotPermitted();
        }

        var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var input = ClassWrites.ParseClose(body!);
        if (!input.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, input.Error!);
        }

        var id = ClassGuards.IdOf(class_id);
        await using var tx = await source.BeginAsync(ct);
        if (await ClassWrites.ClosableAsync(tx, id, ct) is { } blocked)
        {
            return Refused(blocked);
        }

        var auditId = await ClassWrites.CloseAsync(tx, clock, (int)id, input.Value!, caller.Token, ct);
        if (auditId is null)
        {
            return Refused(ClassWrites.NotActive(id, "I"));
        }

        await tx.CommitAsync(ct);
        return Results.Json(new Dictionary<string, object?> { ["deactivated"] = true, ["classId"] = id, ["auditId"] = auditId.Value }, ClassesJson.Answers.Answer);
    }

    private static IResult Refused(ClassWrites.NotClosable why) => Problem.Detail(why.Status, why.Detail);
}
