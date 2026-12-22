using System.Data.Common;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Identity.Api;
using Tsr.Membership.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClassStudentEdit;

// Slice: PUT /classes/{class_id}/students/{token} {name, email, mobile, notes, birthYear?} -> edit a student; answers with the roster payload (domain/ClassRoster.cs). Contract: spec/api.yaml.
// PHP: routes/class_manage.php route_class_student_update (:798), ClassStudentsModel::studentEmailError, canChangeEmail, updateStudentInClass. Order: active complete class (404), classes:update on the class (403, "manage this
// class"; the teacher does not hold it), the member is on the active roster (404), each of the four fields absent or null (empty) or text of at most 500 characters (422 "<f> must be text of at most 500 characters"), trimmed;
// the email (domain/StudentEditRules.cs: another member's token address, then a malformed one, 422), then identity's command: a different email is refused (422 "This member signs in with their own email; it cannot be changed
// here.") unless the member's address is blank or <token>@thestrongrope.com AND they have no Firebase link. Then one transaction: identity's ChangeEmailAsync (only a non-blank email), membership's ChangeContactAsync (the
// name only when not "" or "0" as PHP empty(); the mobile ALWAYS, an omitted one wipes it) and the note on every enrolment row of the pair (always, "" when omitted). Any database failure (a value too long for its column)
// rolls everything back: 422 "Failed to update student". No other field is read (no mass assignment), no history row. An email another member already has is 422 "This email already belongs to another member." (decided 11 Nov 2026; PHP has no such check).
// Deviations: the email column holds 255 characters here and 200 in PHP; a NUL in a field is 422 (PostgreSQL cannot store it). Events: identity.member_email_changed, membership.member_contact_changed (written by the owners'
// commands) and classes.student_edited (the note), each in the same transaction. PHP's search touch is not sent (PHP has none for this route).
// Not PHP: birthYear (issue 410, capability extra-student-birth-year). Absent: the stored year stays (store-live builds do not send it); null or "": cleared; a whole number from 1900 to the current year: stored; anything
// else 422. A year for a student who is not an extra student (domain/ExtraStudent.cs, read in the transaction before the edit, for every account of the token) is 422. The year is written by membership's command and is
// in no event.

internal static class ClassStudentEditSlice
{
    private const int MaxField = 500;
    private const int MaxAccounts = 10;
    private static readonly string[] Fields = ["name", "email", "mobile", "notes"];

    internal sealed record StudentEdited(int ClassId, int Token, int EditedBy);

    private sealed record Input(Dictionary<string, string> Values, BirthYear.Sent BirthYear);

    public static IEndpointRouteBuilder MapClassStudentEdit(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/classes/{class_id}/students/{token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string class_id,
        string token,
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

        var head = await ClassGuards.FindActiveClassAsync(source, ClassGuards.IdOf(class_id), ct);
        if (head is null)
        {
            return Refusals.ClassNotFound();
        }

        if (!await permissions.CanAsync(caller, "classes:update", AccessTarget.ForClass(head.Id), ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to manage this class");
        }

        var student = ClassGuards.TokenOf(token);
        if (!await ClassRoster.IsActiveAsync(source, head.Id, student, ct))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "Student not found in this class");
        }

        var (body, refusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var values = ReadFields(body!, out var fieldError);
        if (fieldError is not null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, fieldError);
        }

        var emailError = StudentEditRules.EmailError(student, values["email"]);
        if (emailError is not null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, emailError);
        }

        var currentYear = clock.GetUtcNow().Year;
        if (!BirthYear.TryRead(body!.Get("birthYear"), currentYear, out var birthYear))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, BirthYear.Refusal(currentYear));
        }

        var saved = await SaveAsync(source, clock, head.Id, student, new Input(values, birthYear), caller.Token, ct);
        return saved switch
        {
            Outcome.EmailTaken => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This email already belongs to another member."),
            Outcome.EmailRefused => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This member signs in with their own email; it cannot be changed here."),
            Outcome.NotExtraStudent => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "A year of birth can only be recorded for an extra student"),
            Outcome.Failed => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Failed to update student"),
            _ => Results.Json(await ClassRoster.BuildAsync(source, permissions, caller, head.Id, ct), ClassesJson.Answers.Answer),
        };
    }

    private static Dictionary<string, string> ReadFields(JsonBody body, out string? error)
    {
        var values = new Dictionary<string, string>();
        error = null;
        foreach (var field in Fields)
        {
            var value = body.Get(field);
            var text = value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? string.Empty : value.ValueKind == JsonValueKind.String ? value.GetString()! : null;
            if (text is null || PhpText.CodePointCount(text) > MaxField || text.Contains('\0', StringComparison.Ordinal))
            {
                error = $"{field} must be text of at most {MaxField} characters";
                return values;
            }

            values[field] = PhpText.Trim(text);
        }

        return values;
    }

    private enum Outcome
    {
        Saved,
        EmailRefused,
        EmailTaken,
        NotExtraStudent,
        Failed,
    }

    private static async Task<Outcome> SaveAsync(NpgsqlDataSource source, TimeProvider clock, int classId, int student, Input input, int by, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        try
        {
            if (input.BirthYear.Year is not null && !await IsExtraStudentAsync(tx, student, ct))
            {
                return Outcome.NotExtraStudent;
            }

            var values = input.Values;
            var email = await ChangeEmailAsync(tx, clock, student, values["email"], ct);
            if (email != Outcome.Saved)
            {
                return email;
            }

            var name = StudentEditRules.NameToWrite(values["name"]);
            if ((name?.Length ?? 0) > MembershipCommands.MaxNameLength || values["mobile"].Length > MembershipCommands.MaxMobileLength)
            {
                return Outcome.Failed;
            }

            await MembershipCommands.ChangeContactAsync(tx, student, name, values["mobile"], clock, ct);
            if (input.BirthYear.Present)
            {
                await MembershipCommands.ChangeBirthYearAsync(tx, student, input.BirthYear.Year, ct);
            }

            var notes = values["notes"];
            await tx.ExecuteAsync($"update classes.class_students set notes = {notes} where class_id = {classId} and token_no = {student}", ct);
            await Outbox.WriteAsync(tx, "classes.student_edited", new StudentEdited(classId, student, by), ClassesJson.Default.StudentEdited, clock, ct);
            await tx.CommitAsync(ct);
            return Outcome.Saved;
        }
        catch (DbException)
        {
            return Outcome.Failed;
        }
    }

    // Identity's half: Saved when there is nothing to change or the address was changed.
    private static async Task<Outcome> ChangeEmailAsync(DbTx tx, TimeProvider clock, int student, string email, CancellationToken ct)
    {
        if (email.Length == 0)
        {
            return Outcome.Saved;
        }

        if (await IdentityCommands.EmailTakenAsync(tx, student, email, ct))
        {
            return Outcome.EmailTaken;
        }

        return await IdentityCommands.ChangeEmailAsync(tx, student, email, clock, ct) ? Outcome.Saved : Outcome.EmailRefused;
    }

    // A token is not unique: the year is written to every account of the token, so each of them has to be an extra student.
    private static async Task<bool> IsExtraStudentAsync(DbTx tx, int token, CancellationToken ct)
    {
        var accounts = await tx.ListAsync(
            $"""
            select u.email as "Email", u.has_firebase_link as "HasFirebaseLink", u.has_signed_in as "HasSignedIn"
            from identity.v_users u where u.token = {token}
            limit {MaxAccounts}
            """,
            row => ExtraStudent.Is(token, row.TextOrNull("Email"), row.Bool("HasFirebaseLink"), row.Bool("HasSignedIn")),
            ct);
        return accounts.Count is > 0 and < MaxAccounts && accounts.TrueForAll(extra => extra);
    }
}
