using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.StudentCard;

// Slice: GET /students/{token} -> {token, name, gender, classes[{id, code, level}], birthYear?}: a member with a live enrolment in an active class, showing only the classes the caller's classes:read reaches and those they may
// set the MCQ flag in (class-students:update: the class's teacher; not PHP). Permission classes:read (403); a token of 0 or less, an unknown member, a member in no class or in none the caller is shown is 404 "Person not found"
// (one answer for all). Carries no contact details. birthYear (issue 410, not PHP) is a key only for a caller with classes:update or class-students:update on a current class of the member. Contract: spec/api.yaml.
// PHP: routes/entity_cards.php route_students_card, EntityAccessModel::studentCardFor and currentClasses. Queries: the member, the member's current classes (one query with the level name from classes.v_classes).
// Copied: gender is CardRules.GenderOf; the classes are in code order and a class with no level has the level "" ; two enrolments in one class list it twice; the token is read as PHP's (int) cast.

internal static class StudentCardSlice
{
    private const int EarliestBirthYear = 1900;

    private sealed record MemberRow(string? Name, string? Gender);

    private sealed record ClassRow(int Id, string Code, int? Gender, string? Level);

    internal sealed record ClassItem(int Id, string Code, string Level);

    public static IEndpointRouteBuilder MapStudentCard(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/students/{token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "classes:read", AccessTarget.None, ct))
        {
            return Refusals.NotPermitted();
        }

        var value = PhpValue.IntOfText(token);
        if (value is <= 0 or > int.MaxValue)
        {
            return NotFound();
        }

        var member = (await source.ListAsync(
            $"""
            select p.name::text as "Name", p.gender::text as "Gender" from identity.v_users u
            left join membership.member_profiles p on p.user_id = u.id
            where u.token = {(int)value} order by u.id limit 1
            """,
            row => new MemberRow(row.TextOrNull("Name"), row.TextOrNull("Gender")),
            ct)).FirstOrDefault();
        if (member is null)
        {
            return NotFound();
        }

        var reach = await permissions.ReachAsync(caller, "classes:read", ct);
        var current = await source.ListAsync(
            $"""
            select c.id as "Id", c.code::text as "Code", c.gender as "Gender", c.level_name::text as "Level"
            from classes.v_enrolments cs
            join classes.v_classes c on c.id = cs.class_id and c.status = 'A'
            where cs.token_no = {(int)value} and cs.removed_at is null
            order by c.code::text collate "C"
            limit 200
            """,
            row => new ClassRow(row.Int("Id"), row.Text("Code"), row.IntOrNull("Gender"), row.TextOrNull("Level")),
            ct);
        var classIds = current.Select(c => c.Id).Distinct().ToList();
        var flagSetter = await AllowedOnAsync(permissions, caller, "class-students:update", classIds, ct);
        var classes = current
            .Where(c => flagSetter.Contains(c.Id) || CardRules.Reaches(reach.All, reach.Gender, reach.ClassIds, c.Id, c.Gender))
            .Select(c => new ClassItem(c.Id, c.Code, c.Level ?? string.Empty))
            .ToList();
        if (classes.Count == 0)
        {
            return NotFound();
        }

        var answer = new Dictionary<string, object?>
        {
            ["token"] = value,
            ["name"] = member.Name ?? string.Empty,
            ["gender"] = CardRules.GenderOf(member.Gender),
            ["classes"] = classes,
        };
        if (flagSetter.Count > 0 || (await AllowedOnAsync(permissions, caller, "classes:update", classIds, ct)).Count > 0)
        {
            answer["birthYear"] = await BirthYearAsync(source, (int)value, clock.GetUtcNow().Year, ct);
        }

        return Results.Json(answer, MembershipJson.Answers.Answer);
    }

    // The classes the caller may do the action on. A caller who holds the action nowhere costs no class query.
    private static async Task<IReadOnlyList<int>> AllowedOnAsync(Permissions permissions, Caller caller, string action, IReadOnlyList<int> classIds, CancellationToken ct)
    {
        if (!await permissions.CanAsync(caller, action, AccessTarget.None, ct))
        {
            return [];
        }

        var allowed = new List<int>();
        foreach (var classId in classIds)
        {
            if (await permissions.CanAsync(caller, action, AccessTarget.ForClass(classId), ct))
            {
                allowed.Add(classId);
            }
        }

        return allowed;
    }

    // The member's own latest plausible answer on the class request form, else what staff recorded on the profile.
    private static async Task<int?> BirthYearAsync(NpgsqlDataSource source, int token, int currentYear, CancellationToken ct) =>
        (await source.ListAsync(
            $"""
            select coalesce(
              (select r.birth_year from membership.class_registrations r
               where r.token = {token} and r.birth_year between {EarliestBirthYear} and {currentYear}
               order by r.created_at desc, r.id desc limit 1),
              (select p.birth_year from identity.v_users u
               join membership.member_profiles p on p.user_id = u.id
               where u.token = {token} and p.birth_year between {EarliestBirthYear} and {currentYear}
               order by u.id limit 1)) as "Year"
            """,
            row => row.IntOrNull("Year"),
            ct))[0];

    private static IResult NotFound() => Problem.Detail(StatusCodes.Status404NotFound, "Person not found");
}
