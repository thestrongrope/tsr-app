using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassCreate;

// Slice: POST /classes {gender, levelId, location, city, country, teacher, tags, schedules} -> create a class; 201 {classId}. Contract: spec/api.yaml.
// PHP: routes/class_manage.php route_class_create (:608), ClassesModel::create. Order: body, gender is the integer 1 or 2 (422), classes:create for that gender (403), levelId (422), location, city, country (required,
// <= 300 characters, trimmed), teacher (a candidate for the gender), tags, schedules (at least one slot; topics are checked but not stored), then the rate limit (409 "This class was just created": one class per
// gender, level, location, city and country a minute, counted even if the insert fails). The code is the level's code (SM AG MK AY B; SL ABL ML AL BL for ladies) and the name the level's name, each with the count of
// the level's and gender's classes plus one; the share link is ten random base-36 characters (PHP's trigger). Rows: the class, its live tags, its slots. Not written: language, format (the column defaults), audit.
// Deviation: a NUL byte in a text field is a 422 (PostgreSQL text cannot hold it). The rate limit is in memory (MemberRateLimit, keyed by a hash of the signature) where PHP keeps a file per signature.
// Event: classes.class_created (outbox). The admin_access_log row PHP writes goes through platform's published command.

internal static class ClassCreateSlice
{
    public static IEndpointRouteBuilder MapClassCreate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/classes", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!PhpValue.IsInt(body!.Get("gender"), out var gender) || gender is not (1 or 2))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "gender must be 1 (gents) or 2 (ladies)");
        }

        if (!await permissions.CanAsync(caller, "classes:create", AccessTarget.ForGender((int)gender), ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to create a class");
        }

        await ClassGuards.LogAdminAccessAsync(context, permissions, caller, ct);
        await using var tx = await source.BeginAsync(ct);
        var input = await ClassWrites.ParseNewAsync(tx, body, (int)gender, ct);
        if (!input.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, input.Error!);
        }

        if (!limit.Allow("class_create", ClassWrites.Signature(input.Value!), 1, 60))
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "This class was just created");
        }

        var (id, _) = await ClassWrites.CreateAsync(tx, clock, input.Value!, caller.Token, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new Dictionary<string, object?> { ["classId"] = id }, ClassesJson.Answers.Answer, contentType: null, statusCode: StatusCodes.Status201Created);
    }
}
