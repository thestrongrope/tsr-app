using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminClassesMissingDetails;

// Slice: GET /admin/classes/missing-details -> {classes}: the active classes with no start date, no language or no city (a city of spaces counts as none), each with its id, code, name, level, teacher
// and `missing`, the names of what it lacks in this order: startDate, language, city. New in this API (issue 389, GAPS-R1 to R3); PHP has no such route. Contract: spec/api.yaml.
// Guard: the reach of classes:update, as the class list applies its reach of classes:read: every class, one gender's, or the assigned ones. A caller with no such reach gets 403; a coordinator with
// no assigned class gets an empty list. Teacher is "" when the class has none. Bound: 5000 classes.

internal static class AdminClassesMissingDetailsSlice
{
    private const int MaxClasses = 5000;

    internal sealed record MissingRow(int Id, string Code, string Name, string Level, string Teacher, IReadOnlyList<string> Missing);

    internal sealed record Body(IReadOnlyList<MissingRow> Classes);

    public static IEndpointRouteBuilder MapAdminClassesMissingDetails(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/classes/missing-details", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var reach = await permissions.ReachAsync(caller, "classes:update", ct);
        if (!reach.All && reach.Gender is null && reach.AssignedOnlyIds is null)
        {
            return Refusals.NotPermitted();
        }

        var rows = await QueryAsync(source, reach, ct);
        return Results.Json(new Body(rows), ClassesJson.Answers.MissingDetailsBody);
    }

    private static async Task<List<MissingRow>> QueryAsync(NpgsqlDataSource source, Reach reach, CancellationToken ct)
    {
        var all = reach.All;
        var gender = reach.Gender;
        var ids = reach.ClassIds.ToArray();
        return await source.ListAsync(
            $"""
                select c.id as "Id", c.code as "Code", c.name as "Name", coalesce(cl.name, '') as "Level", coalesce(t.name, '') as "Teacher",
                       (c.started_on is null) as "NoStart", (c.language_id is null) as "NoLanguage", (c.city is null or btrim(c.city::text) = '') as "NoCity"
                from classes.classes c
                left join classes.class_levels cl on cl.id = c.class_level_id
                left join membership.v_members t on t.token = c.teacher
                where c.status = 'A'
                  and (c.started_on is null or c.language_id is null or c.city is null or btrim(c.city::text) = '')
                  and ({all} or ({gender}::int is not null and c.gender = {gender}::int) or c.id = any({ids}))
                order by c.code, c.id
                limit {MaxClasses}
                """,
            row => new MissingRow(row.Int("Id"), row.Text("Code"), row.Text("Name"), row.Text("Level"), row.Text("Teacher"), Missing(row.Bool("NoStart"), row.Bool("NoLanguage"), row.Bool("NoCity"))),
            ct);
    }

    private static List<string> Missing(bool noStart, bool noLanguage, bool noCity)
    {
        var names = new List<string>(3);
        if (noStart)
        {
            names.Add("startDate");
        }

        if (noLanguage)
        {
            names.Add("language");
        }

        if (noCity)
        {
            names.Add("city");
        }

        return names;
    }
}
