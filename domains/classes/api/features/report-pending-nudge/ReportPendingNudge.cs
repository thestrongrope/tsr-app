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

        var (title, text) = PendingMessage.Of(teacher, period!.ToDay);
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
}
