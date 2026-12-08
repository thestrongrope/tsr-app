using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Notifications.Api.Domain;

namespace Tsr.Notifications.Api.Workers;

/// <summary>What a run needs. <c>Zone</c> is the zone whose calendar day is "today" for the once-a-day rule (setting <c>TSR_NOTIFIER_TZ</c>); <c>Pause</c> is the wait after each message that went out.</summary>
internal sealed record ReminderDeps(NpgsqlDataSource Db, INotifier Gateway, IConductionReport Report, TimeProvider Clock, string Zone, TimeSpan Pause, ILogger Log);

/// <summary>How a run ended, as the tick and the tests read it.</summary>
internal sealed record RunOutcome(long RunId, string Status, int Sent, int Skipped, int Failed);

/// <summary>
/// One WhatsApp reminder run, carried out on a run row that already exists (status <c>running</c>). Node: <c>notifier/weekly-job.js</c> <c>runWeekly</c> (:15), in its order:
/// the reminder is read; the window is computed (<see cref="ReminderWindow"/>) and written on the run; no window finishes it <c>no_window</c>; the report is read; unless it is a dry run, a gateway that is not connected fails the whole run;
/// then one message at a time: no usable number is <c>failed</c>; a dry run records <c>dry_run</c> and counts it as sent; a number that already has a <c>sent</c> message today is <c>skipped</c>; otherwise the message goes through the gateway
/// (<c>sent</c> then the pause, or <c>failed</c> with the gateway's error text). The run ends <c>completed</c> or <c>dry_run</c>. Any other failure ends it <c>failed</c> with a text.
/// Deviations from Node: counts so far stay on a failed run (Node reset them to 0, so a run that had sent ten messages read 0 sent); the error text of "not connected" has a colon where Node had a dash;
/// "today" for the once-a-day rule is bounded by the zone's real midnights (Node added 24 hours to the first); a number over 20 digits is "no usable number" (the column holds 20); the unknown-reminder case fails the run (Node left a placeholder run running).
/// Nothing here logs a number, a name or a message text: the log holds the run id, the status and counts.
/// </summary>
internal static class WhatsAppRunner
{
    public const string NotConnected = "WhatsApp is not connected: link it from the admin screen before running.";
    public const string NoUsableNumber = "no usable number: check the number and country on the profile";

    public static async Task<RunOutcome> ExecuteAsync(ReminderDeps deps, long runId, int? reminderId, bool dryRun, CancellationToken ct)
    {
        var counts = new RunCounts();
        try
        {
            var reminder = reminderId is { } id ? await WhatsAppLedger.ReminderAsync(deps.Db, id, ct) : null;
            if (reminder is null)
            {
                throw new RunProblem("The reminder this run was started for no longer exists.");
            }

            return await RunAsync(deps, runId, reminder, dryRun, counts, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // The text is shown to an admin: a RunProblem is written for that; anything else gives only its type (a message can hold SQL or an address).
            var text = e is RunProblem ? e.Message : $"The run stopped on an unexpected {e.GetType().Name}.";
            return await FinishAsync(deps, runId, RunStatus.Failed, counts, text, ct);
        }
    }

    private static async Task<RunOutcome> RunAsync(ReminderDeps deps, long runId, ReminderRow reminder, bool dryRun, RunCounts counts, CancellationToken ct)
    {
        var today = ReminderWindow.Today(deps.Clock.GetUtcNow(), reminder.Timezone);
        var lastTo = await WhatsAppLedger.LastToDateAsync(deps.Db, reminder.Id, ct);
        var window = ReminderWindow.For(today, reminder.LeewayDays, lastTo);
        await WhatsAppLedger.SetWindowAsync(deps.Db, runId, window, reminder, ct);
        if (window is not { } span)
        {
            return await FinishAsync(deps, runId, RunStatus.NoWindow, counts, null, ct);
        }

        var messages = await ReadReportAsync(deps, reminder, span, ct);
        if (!dryRun && messages.Count > 0 && !NotifierGateway.IsConnected(await deps.Gateway.StatusAsync(ct)))
        {
            throw new RunProblem(NotConnected);
        }

        foreach (var message in messages)
        {
            await HandleAsync(deps, runId, message, dryRun, counts, ct);
        }

        return await FinishAsync(deps, runId, dryRun ? RunStatus.DryRun : RunStatus.Completed, counts, null, ct);
    }

    // reminder-types.js: the only kind is cform_missing; an unset city or country is left out.
    private static async Task<IReadOnlyList<ConductionMessage>> ReadReportAsync(ReminderDeps deps, ReminderRow reminder, SendWindow window, CancellationToken ct)
    {
        if (reminder.Type != "cform_missing")
        {
            throw new RunProblem($"unknown reminder type: {reminder.Type}");
        }

        var city = string.IsNullOrEmpty(reminder.City) ? null : reminder.City;
        var country = string.IsNullOrEmpty(reminder.Country) ? null : reminder.Country;
        var report = await deps.Report.ReadAsync(new ConductionQuery(reminder.Gender, reminder.Lang, reminder.Levels, reminder.LeewayDays, city, country, window.From, window.To), ct);
        return report.IsSuccess ? report.Value! : throw new RunProblem(report.Error!);
    }

    private static async Task HandleAsync(ReminderDeps deps, long runId, ConductionMessage message, bool dryRun, RunCounts counts, CancellationToken ct)
    {
        var mobile = ReminderMobile.Format(message.TeacherMobile);
        if (mobile.Length == 0)
        {
            counts.Failed++;
            await RecordAsync(deps, runId, mobile, message, RunStatus.Failed, NoUsableNumber, ct);
            return;
        }

        if (dryRun)
        {
            counts.Sent++;
            await RecordAsync(deps, runId, mobile, message, RunStatus.DryRun, null, ct);
            return;
        }

        if (await SentTodayAsync(deps, mobile, ct))
        {
            counts.Skipped++;
            await RecordAsync(deps, runId, mobile, message, "skipped", null, ct);
            return;
        }

        var answer = await deps.Gateway.SendAsync(mobile, message.Message, ct);
        if (answer.Status != 200)
        {
            counts.Failed++;
            await RecordAsync(deps, runId, mobile, message, RunStatus.Failed, NotifierGateway.FailureText(answer), ct);
            return;
        }

        counts.Sent++;
        await RecordAsync(deps, runId, mobile, message, "sent", null, ct);
        if (deps.Pause > TimeSpan.Zero)
        {
            await Task.Delay(deps.Pause, ct);
        }
    }

    private static Task RecordAsync(ReminderDeps deps, long runId, string mobile, ConductionMessage message, string status, string? error, CancellationToken ct) =>
        WhatsAppLedger.RecordMessageAsync(deps.Db, runId, mobile, message.TeacherName, message.TotalMissing, message.Message, status, error, deps.Clock.GetUtcNow(), ct);

    // db.js localDayBoundsUtc (:129): "today" is the configured zone's calendar day.
    private static async Task<bool> SentTodayAsync(ReminderDeps deps, string mobile, CancellationToken ct)
    {
        var zone = WallClock.Zone(deps.Zone) ?? throw new RunProblem("The notifier time zone setting is not a time zone this server knows.");
        var today = WallClock.Local(deps.Clock.GetUtcNow(), zone).Date;
        return await WhatsAppLedger.SentBetweenAsync(deps.Db, mobile, WallClock.At(today, zone), WallClock.At(today.AddDays(1), zone), ct);
    }

    private static async Task<RunOutcome> FinishAsync(ReminderDeps deps, long runId, string status, RunCounts counts, string? error, CancellationToken ct)
    {
        await WhatsAppLedger.FinishAsync(deps.Db, runId, status, counts, error, deps.Clock.GetUtcNow(), ct);
        NotifyLog.ReminderRunEnded(deps.Log, runId, status, counts.Sent, counts.Skipped, counts.Failed);
        return new RunOutcome(runId, status, counts.Sent, counts.Skipped, counts.Failed);
    }
}
