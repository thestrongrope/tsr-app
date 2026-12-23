using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Identity.Api;
using Tsr.Membership.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassExtraStudentsMigrate;

// Slice: POST /classes/{class_id}/extra-students/migrate (no body) -> turn the class's legacy free text (classes.extra_students) into members. Contract: spec/api.yaml.
// PHP: web/edit_class.php (:22-48) and ClassesModel::migrateExtraStudents (models/classes.php:1492). Order: the class exists, whatever its status (404; PHP reads it without the status filter), classes:update on the class
// (403; PHP's page guard), then ONE transaction that locks the class row, reads the text and parses it (domain/ExtraStudentLines.cs: PHP's trim, empty() and position rules). For each line: a member as bulk add makes one
// (identity's CreateMemberAsync, membership's CreateProfileAsync with the class's gender), the enrolment (Enrolment.AddAsync, no added_by as PHP), and the attendance of that position (class_attendance.token = position and
// extra_student = 1, in this class's sessions) rewritten to the new token with extra_student = 0. Then extra_students is set to NULL (only when at least one member was made, as PHP). Answer, 200, as PHP's JSON:
// {success: true, message, data: {success, errors, students: [{token, email, name, mobile, attendance_records}], attendance_migrated}} or {success: false, message: "No students migrated: ..."} (no text, or only empty names;
// nothing changes). The lock makes a second call, even a simultaneous one, the "No extra students to migrate" answer.
// Deviations: all or nothing (PHP lets one name fail alone and commits the rest; PostgreSQL cannot go on after a failed statement): any failure is 500 "Nothing was migrated. Please try again."; more than 200 lines is 422
// (PHP has no cap); no admin audit row (PHP's page writes none); 404 for a missing class (PHP answers 200 {success: false}). Events: classes.student_enrolled (source "extra_students") per member and
// classes.extra_students_migrated, plus identity.member_created and membership.member_created per member. PHP's search touch is not sent.

internal static class ClassExtraStudentsMigrateSlice
{
    internal sealed record ExtraStudentsMigrated(int ClassId, int Students, int AttendanceMoved, int MigratedBy);

    private sealed record ClassRow(int Id, int Gender);

    private sealed record Migrated(int Token, string Name, string Mobile, int Attendance);

    public static IEndpointRouteBuilder MapClassExtraStudentsMigrate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/classes/{class_id}/extra-students/migrate", HandleAsync).RequireMember(createsMember: true);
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

        var rows = await source.ListAsync(
            $"""select id as "Id", gender as "Gender" from classes.classes where id = {ClassGuards.IdOf(class_id)} limit 1""",
            row => new ClassRow(row.Int("Id"), row.Int("Gender")),
            ct);
        if (rows.Count == 0)
        {
            return Refusals.ClassNotFound();
        }

        var head = rows[0];
        if (!await permissions.CanAsync(caller, "classes:update", AccessTarget.ForClass(head.Id), ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to manage this class");
        }

        try
        {
            return await MigrateAsync(source, clock, head, caller.Token, ct);
        }
        catch (Exception e) when (e is DbException or InvalidOperationException or ArgumentException)
        {
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was migrated. Please try again.");
        }
    }

    private static async Task<IResult> MigrateAsync(NpgsqlDataSource source, TimeProvider clock, ClassRow head, int by, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var texts = await tx.ListAsync(
            $"""select extra_students as "Value" from classes.classes where id = {head.Id} for update""",
            row => row.TextOrNull("Value"),
            ct);
        var parsed = ExtraStudentLines.Parse(texts.Count == 0 ? null : texts[0]);
        if (parsed.KeptLines == 0)
        {
            return Failure("No extra students to migrate");
        }

        if (parsed.KeptLines > ExtraStudentLines.MaxLines)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, $"At most {ExtraStudentLines.MaxLines} extra students can be migrated at once");
        }

        if (parsed.Lines.Count == 0)
        {
            return Failure(string.Join(", ", parsed.Errors));
        }

        var made = new List<Migrated>();
        foreach (var line in parsed.Lines)
        {
            made.Add(await MigrateLineAsync(tx, clock, head, line, by, ct));
        }

        await tx.ExecuteAsync($"update classes.classes set extra_students = null where id = {head.Id}", ct);
        var moved = made.Sum(m => m.Attendance);
        await Outbox.WriteAsync(tx, "classes.extra_students_migrated", new ExtraStudentsMigrated(head.Id, made.Count, moved, by), ClassesJson.Default.ExtraStudentsMigrated, clock, ct);
        await tx.CommitAsync(ct);
        return Success(made, parsed.Errors, moved);
    }

    private static async Task<Migrated> MigrateLineAsync(DbTx tx, TimeProvider clock, ClassRow head, ExtraStudentLines.Line line, int by, CancellationToken ct)
    {
        var token = await IdentityCommands.CreateMemberAsync(tx, clock, ct);
        await MembershipCommands.CreateProfileAsync(tx, token, line.Name, head.Gender.ToString(CultureInfo.InvariantCulture), line.Mobile, null, clock, ct);
        if (!await Enrolment.AddAsync(tx, head.Id, token, null, ct))
        {
            throw new InvalidOperationException("The new member could not be enrolled.");
        }

        var attendance = await tx.ExecuteAsync(
            $"""
            update classes.class_attendance ca set token = {token}, extra_student = 0
            from classes.class_sessions s
            where s.id = ca.session_id and s.class_id = {head.Id} and ca.token = {line.Position} and ca.extra_student = 1
            """,
            ct);
        await Outbox.WriteAsync(tx, "classes.student_enrolled", new StudentEnrolled(head.Id, token, by, "extra_students"), ClassesJson.Default.StudentEnrolled, clock, ct);
        return new Migrated(token, line.Name, line.Mobile, attendance);
    }

    private static IResult Failure(string reason) =>
        Results.Json(
            new Dictionary<string, object?> { ["success"] = false, ["message"] = "No students migrated: " + reason },
            ClassesJson.Answers.Answer);

    private static IResult Success(List<Migrated> made, IReadOnlyList<string> errors, int moved)
    {
        var students = made.Select(m => new Dictionary<string, object?>
        {
            ["token"] = m.Token,
            ["email"] = m.Token.ToString(CultureInfo.InvariantCulture) + "@thestrongrope.com",
            ["name"] = m.Name,
            ["mobile"] = m.Mobile,
            ["attendance_records"] = m.Attendance,
        }).ToList();
        var data = new Dictionary<string, object?>
        {
            ["success"] = made.Count,
            ["errors"] = errors.Cast<object?>().ToList(),
            ["students"] = students,
            ["attendance_migrated"] = moved,
        };
        return Results.Json(
            new Dictionary<string, object?>
            {
                ["success"] = true,
                ["message"] = $"Successfully migrated {made.Count} student(s) with {moved} attendance records",
                ["data"] = data,
            },
            ClassesJson.Answers.Answer);
    }
}
