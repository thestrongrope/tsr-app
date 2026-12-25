using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportThisWeek;

// Slice: GET /reports/this-week?gender -> {gender, week{from, to}, summary{met, of, formsMissing, attendance, flagged}, stages{cform, conduction, attendance, alignment, met, attended}}: the class coordinator's review of the last
// completed week (a row per class and stage: teacher, teacher mobile where the caller may see it, detail, action message or call, quiet subjects). Contract: spec/api.yaml.
// PHP: routes/this_week.php route_reports_this_week (:22), thisweek.php report and assemble (the rules are ThisWeekRules), mis.php weeklyReport, weekAttendance, subjectsTaughtOnDays, lastCompletedWeek. Scope: the gender and
// reports:read as every report (ReportScope), the classes of weekly (the reach and, for an assigned-only classes:read, the assigned classes) for the rows and the subjects taught (PHP reads the subjects for the plain reach; only the rows' classes are looked up, so the answer is the same).
// Queries: the class ids of the scope, WeekReview's (domain/WeekReview.cs, shared with the saved reports), the teachers' gender and mobile.
// Copied: the teacher's mobile is shown only for a teacher TeachersModel::canView allows (teachers:lookup, decided per gender: every listed teacher teaches).

internal static class ReportThisWeekSlice
{
    internal sealed record WeekItem(string From, string To);

    internal sealed record Answer(int Gender, WeekItem Week, ThisWeekRules.Summary Summary, ThisWeekRules.Stages Stages);

    private sealed record TeacherRow(int Token, string? Gender, string? Mobile, string? Country);

    public static IEndpointRouteBuilder MapReportThisWeek(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/this-week", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (scope, refusal) = await ReportScope.OpenAsync(context, permissions, caller, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var ids = await ReportScope.KeepAssignedAsync(await scope!.ClassIdsAsync(db, 0, ct), permissions, caller, ct);
        var review = await WeekReview.LoadAsync(db, ids, today, ct);
        var mobiles = await MobilesAsync(db, permissions, caller, review.Classes, ct);
        var screen = WeekReview.Assemble(review, mobiles);
        return Results.Json(new Answer(scope.Gender, new WeekItem(Day(review.From), Day(review.To)), screen.Summary, screen.Stages), ClassesJson.Answers.ReportThisWeek);
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // PHP teacherMobiles: a teacher's mobile only where TeachersModel::canView allows; the decision depends on the teacher's gender alone (every listed teacher teaches a class).
    private static async Task<Dictionary<int, string>> MobilesAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, IReadOnlyList<WeekReview.ClassRow> classes, CancellationToken ct)
    {
        var tokens = classes.Where(c => c.TeacherToken is not null).Select(c => c.TeacherToken!.Value).Distinct().ToArray();
        if (tokens.Length == 0 || !await permissions.CanAsync(caller, "teachers:lookup", AccessTarget.None, ct))
        {
            return [];
        }

        var rows = await db.ListAsync(
            $"""
                select m.token as "Token", m.gender::text as "Gender", m.mobile::text as "Mobile", m.country::text as "Country" from membership.v_members m
                where m.token = any({tokens}) order by m.user_id
                """,
            r => new TeacherRow(r.Int("Token"), r.TextOrNull("Gender"), r.TextOrNull("Mobile"), r.TextOrNull("Country")),
            ct);
        var genders = new Dictionary<int, int>();
        foreach (var row in rows)
        {
            genders.TryAdd(row.Token, (int)PhpValue.IntOfText(row.Gender ?? string.Empty));
        }

        var visible = new Dictionary<int, bool>();
        var mobiles = new Dictionary<int, string>();
        foreach (var token in tokens)
        {
            var gender = genders.GetValueOrDefault(token);
            if (!visible.TryGetValue(gender, out var ok))
            {
                ok = await TeacherView.CanViewAsync(permissions, caller, gender, () => Task.FromResult(true), ct);
                visible[gender] = ok;
            }

            if (!ok)
            {
                continue;
            }

            // In full, with the teacher's own country code; one that cannot be completed is left out, as a teacher with no number is.
            var mobile = rows.Where(r => r.Token == token).Select(r => DialableNumber.Of(r.Mobile, r.Country)).LastOrDefault(number => number.Length > 0);
            if (mobile is not null)
            {
                mobiles[token] = mobile;
            }
        }

        return mobiles;
    }
}
