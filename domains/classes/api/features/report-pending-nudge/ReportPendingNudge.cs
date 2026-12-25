using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportPendingNudge;

// Slice: POST /reports/pending/nudge {teacher, send?, fromDay?, toDay?, from?, to?} -> {teacherToken, teacher, title, body, alreadyReminded, lastReminded, sent, deviceCount}: a coordinator reminds a teacher of the class forms and MCQs pending. Contract: spec/api.yaml.
// PHP: routes/reports.php route_reports_pending_nudge (:910), models/pendingnudge.php (message, recordedCriteria, lastReminded, record), mobilenotifications.php (create, fanOut).
// Order as PHP: sign-in, reports:read for the gender (403), teacher a JSON integer above 0 (422 "teacher must be a member token"), send only when exactly true, the period as the report's (domain/PendingReport.cs PeriodOf; 422), the teacher must be in the
// caller's own pending report (the reach, the gender lock and the assigned-classes rule of that report; outside the reach or nothing pending: the same 422), then the answer for a dry run. With send: 429 when reminded in the last 24 hours,
// 429 over 30 reminders an hour per sender (in memory, bucket cc_nudge), then ONE transaction: advisory lock on the teacher, the 24 hours checked again, the notification recorded with criteria {"type":"CC_NUDGE","teacher","classes"}
// and put in the teacher's inbox, and one queued push per device (notifications' published AnnounceAsync); the outbox event classes.teacher_nudged. Nothing is sent: sent:true means "recorded and queued", deviceCount the devices queued for
// (a demo member has none). Deviations: the months span at most 12 (PHP's nudge has no limit; its pending report does), so the report query stays bounded; the message lists the pending dates (issue 381).

internal static class ReportPendingNudgeSlice
{
    private const int LockClass = 7_300_001;
    private const int WindowHours = 24;
    private const int MaxPerHour = 30;
    private const int BodyLimit = 500;
    private const string Greeting = "Salaamun Alaikum";
    private const string SignOff = "TSR CC Team";
    internal const string Title = "Pending C Form Reminder";

    internal sealed record Answer(int TeacherToken, string Teacher, string Title, string Body, bool AlreadyReminded, string? LastReminded, bool Sent, int DeviceCount);

    internal sealed record TeacherNudged(int TeacherToken, int SenderToken, IReadOnlyList<int> ClassIds);

    internal sealed record NudgeCriteria(string Type, int Teacher, IReadOnlyList<int> Classes);

    public static IEndpointRouteBuilder MapReportPendingNudge(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/reports/pending/nudge", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, MemberRateLimit limit, TimeProvider clock, CancellationToken ct)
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

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (!PhpValue.IsInt(body!.Get("teacher"), out var teacherToken) || teacherToken <= 0)
        {
            return Unprocessable("teacher must be a member token");
        }

        var send = body.Get("send").ValueKind == JsonValueKind.True;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var (period, invalid) = PendingReport.PeriodOf(TextOf(body.Get("fromDay")), TextOf(body.Get("toDay")), TextOf(body.Get("from")), TextOf(body.Get("to")), today);
        if (invalid is not null)
        {
            return Unprocessable(invalid);
        }

        var report = await PendingReport.LoadAsync(scope!, period!, string.Empty, db, permissions, caller, today, ct);
        var teacher = report.Teachers.FirstOrDefault(t => t.TeacherToken == teacherToken);
        if (teacher is null)
        {
            return Unprocessable("Nothing is pending for this teacher");
        }

        var (title, text) = Message(teacher, period!.ToDay);
        var last = await LastNudgeInOwnTransactionAsync(db, teacher.TeacherToken, ct);
        var answer = new Answer(teacher.TeacherToken, teacher.Teacher, title, text, last is not null, Stamp(last), false, 0);
        if (!send)
        {
            return Results.Json(answer, ClassesJson.Answers.ReportPendingNudge);
        }

        if (last is not null)
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, AlreadyReminded);
        }

        if (!limit.Allow("cc_nudge", caller.Token, MaxPerHour, 3600))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, "Too many reminders; try again later");
        }

        var now = clock.GetUtcNow();
        var classIds = teacher.Classes.Select(c => c.ClassId).Distinct().ToList();
        var devices = await RecordAsync(db, clock, caller.Token, teacher.TeacherToken, answer, classIds, now, ct);
        if (devices is null)
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, AlreadyReminded);
        }

        return Results.Json(answer with { Sent = true, DeviceCount = devices.Value, LastReminded = Stamp(now) }, ClassesJson.Answers.ReportPendingNudge);
    }

    private const string AlreadyReminded = "This teacher was already reminded in the last 24 hours";

    private static IResult Unprocessable(string detail) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, detail);

    // PHP (string) ($body['from'] ?? default): null when missing or null (the default applies), else the value as text.
    private static string? TextOf(JsonElement value) =>
        value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : PhpValue.Text(value);

    private static string? Stamp(DateTimeOffset? when) =>
        when?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    // The preview read runs in a short transaction of its own, closed before the send path opens its own.
    private static async Task<DateTimeOffset?> LastNudgeInOwnTransactionAsync(NpgsqlDataSource db, int teacher, CancellationToken ct)
    {
        await using var tx = await db.BeginAsync(ct);
        return await NotificationsCommands.LastNudgeAsync(tx, teacher, WindowHours, ct);
    }

    // Null when the teacher was reminded meanwhile; else the devices queued for.
    private static async Task<int?> RecordAsync(NpgsqlDataSource db, TimeProvider clock, int sender, int teacher, Answer message, List<int> classIds, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ExecuteAsync($"select pg_advisory_xact_lock({LockClass}, {teacher})", ct);
        if (await NotificationsCommands.LastNudgeAsync(tx, teacher, WindowHours, ct) is not null)
        {
            return null;
        }

        var criteria = JsonSerializer.Serialize(new NudgeCriteria("CC_NUDGE", teacher, classIds), ClassesJson.Default.NudgeCriteria);
        var data = new Dictionary<string, string>
        {
            ["type"] = "cc_reminder",
            ["title"] = message.Title,
            ["body"] = message.Body,
            ["sent_at"] = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
            ["class_ids"] = string.Join(',', classIds),
        };
        var key = $"cc_nudge:{teacher}:{now.ToUnixTimeSeconds()}";
        var announcement = new Announcement(
            message.Title, message.Body, null, "cc_reminder", key, [teacher],
            Sender: sender, Criteria: criteria, Data: data, ReuseExisting: false, SkipDemoDevices: true);
        var devices = await NotificationsCommands.AnnounceAsync(tx, announcement, ct);
        await Outbox.WriteAsync(tx, "classes.teacher_nudged", new TeacherNudged(teacher, sender, classIds), ClassesJson.Default.TeacherNudged, clock, ct);
        await tx.CommitAsync(ct);
        return devices;
    }

    /// <summary>
    /// PHP PendingNudgeModel::message: the wording every pending C-form reminder shares (English, no name, no form of address). One block per class with its pending dates under the count, the body at most 500
    /// characters: the first class that does not fit gives as many dates as do and "and N more", then "…and N more classes (M forms)" for the rest. A date of another year than <paramref name="periodEnd"/>'s carries its year. The heading is the title.
    /// </summary>
    internal static (string Title, string Body) Message(PendingRules.PendingTeacher teacher, DateOnly periodEnd)
    {
        ArgumentNullException.ThrowIfNull(teacher);
        var classes = teacher.Classes;
        var all = classes.Select(c => Block(c, periodEnd, c.Dates.Count)).ToList();
        var whole = Render(all);
        if (Fits(whole))
        {
            return (Title, whole);
        }

        var shown = 0;
        while (shown < classes.Count && Fits(Render(WithRest(all.Take(shown + 1), classes.Skip(shown + 1)))))
        {
            shown++;
        }

        return (Title, Render(Cut(all.Take(shown), classes.Skip(shown).ToList(), periodEnd)));
    }

    // The blocks already shown, then the next class with as many dates as fit (at least one), then the line of the classes left out.
    private static List<string> Cut(IEnumerable<string> shown, List<PendingRules.PendingClass> left, DateOnly periodEnd)
    {
        var blocks = shown.ToList();
        if (left.Count > 0)
        {
            for (var dates = left[0].Dates.Count - 1; dates > 0; dates--)
            {
                var candidate = WithRest(blocks.Append(Block(left[0], periodEnd, dates)), left.Skip(1));
                if (Fits(Render(candidate)))
                {
                    return candidate;
                }
            }
        }

        return WithRest(blocks, left);
    }

    private static List<string> WithRest(IEnumerable<string> blocks, IEnumerable<PendingRules.PendingClass> rest)
    {
        var shown = blocks.ToList();
        var left = rest.ToList();
        if (left.Count == 0)
        {
            return shown;
        }

        var forms = left.Sum(c => c.NotFilled);
        var counted = forms == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({forms} {(forms == 1 ? "form" : "forms")})");
        shown.Add(string.Create(CultureInfo.InvariantCulture, $"…and {left.Count} more {(left.Count == 1 ? "class" : "classes")}{counted}"));
        return shown;
    }

    private static string Render(IEnumerable<string> blocks) => Greeting + "\n\n" + string.Join("\n\n", blocks) + "\n\n" + SignOff;

    private static bool Fits(string body) => PhpText.CodePointCount(body) <= BodyLimit;

    private static string Block(PendingRules.PendingClass c, DateOnly periodEnd, int dates)
    {
        var lines = new List<string> { "Class Number: " + c.Class };
        if (c.NotFilled > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Pending C Form(s): {c.NotFilled}"));
            var listed = string.Join(", ", c.Dates.Take(dates).Select(d => Short(d, periodEnd)));
            var more = c.Dates.Count - dates;
            lines.Add(more == 0 ? listed : string.Create(CultureInfo.InvariantCulture, $"{listed} and {more} more"));
        }

        if (c.McqPending > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Pending MCQ(s): {c.McqPending}"));
        }

        return string.Join('\n', lines);
    }

    private static string Short(string date, DateOnly periodEnd)
    {
        var day = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return day.ToString(day.Year == periodEnd.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
    }
}
