using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Notifications.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Workers;

/// <summary>What one tick did. <c>Busy</c> is a tick that found another process holding the run lock and did nothing.</summary>
internal sealed record ReminderTickReport(bool Busy, int Recovered, IReadOnlyList<RunOutcome> Runs)
{
    public static ReminderTickReport BusyTick { get; } = new(true, 0, []);
}

/// <summary>
/// One tick of the WhatsApp reminder worker (<c>whatsapp-reminders</c>). It replaces PHP's <c>cli/run_due_reminders.php</c> (the timer that started due reminders) and the notifier's in-memory "run in flight" flag.
/// In order: (1) take the run lock (WA-R8): a PostgreSQL transaction-level advisory lock held for the whole tick by one open transaction that does nothing else (the run's own statements use other connections of the pool),
/// so two processes cannot both send; if another process holds it the tick ends at once, writing nothing (PHP's 409 "try again next minute"); the lock is released when the transaction ends or the process dies.
/// (2) WA-R9: every run still <c>running</c> belongs to no process now (the lock is ours), so it is failed with a clear text. (3) The runs an admin asked for (<see cref="ReminderRuns.RequestRunAsync"/>), oldest first, at most
/// <see cref="MaxRequestedRuns"/>. (4) The reminders that are due (<see cref="ReminderDue"/>, reminderschedule.php): each starts a run with no admin token, which is also the record that stops the next tick starting it again.
/// A tick reads the ledger again after taking the lock, so two ticks cannot both decide a reminder is due. The known limit: a tick holds one idle connection for its whole length (a run is minutes), so a pool of one cannot run it.
/// </summary>
internal static class WhatsAppReminders
{
    /// <summary>The advisory lock's two integers: a class no other code uses (access uses 6001, classes 7200001) and one key.</summary>
    public const int LockClass = 7300001;
    public const int LockKey = 1;

    public const int MaxRequestedRuns = 20;

    public const string StaleText = "The run was left running by a process that stopped, so it was marked failed. Run it again if it matters.";

    public static async Task<ReminderTickReport> TickAsync(ReminderDeps deps, CancellationToken ct)
    {
        await using var guard = await deps.Db.BeginAsync(ct);
        var locked = await guard.ScalarAsync<bool>($"select pg_try_advisory_xact_lock({LockClass}, {LockKey})", ct);
        if (locked != true)
        {
            NotifyLog.ReminderTickBusy(deps.Log);
            return ReminderTickReport.BusyTick;
        }

        var recovered = await WhatsAppLedger.FailStaleAsync(deps.Db, StaleText, deps.Clock.GetUtcNow(), ct);
        if (recovered > 0)
        {
            NotifyLog.RemindersRecovered(deps.Log, recovered);
        }

        var runs = new List<RunOutcome>();
        await RunRequestedAsync(deps, runs, ct);
        await RunDueAsync(deps, runs, ct);
        return new ReminderTickReport(false, recovered, runs);
    }

    private static async Task RunRequestedAsync(ReminderDeps deps, List<RunOutcome> runs, CancellationToken ct)
    {
        for (var taken = 0; taken < MaxRequestedRuns; taken++)
        {
            var queued = await WhatsAppLedger.ClaimQueuedAsync(deps.Db, ct);
            if (queued is null)
            {
                return;
            }

            runs.Add(await WhatsAppRunner.ExecuteAsync(deps, queued.Id, queued.ReminderId, queued.DryRun, ct));
        }
    }

    private static async Task RunDueAsync(ReminderDeps deps, List<RunOutcome> runs, CancellationToken ct)
    {
        foreach (var reminder in await WhatsAppLedger.ScheduledAsync(deps.Db, ct))
        {
            ct.ThrowIfCancellationRequested();
            var last = await WhatsAppLedger.LastScheduledStartAsync(deps.Db, reminder.Id, ct);
            var now = deps.Clock.GetUtcNow();
            if (ReminderDue.DueSlot(reminder.Timing, now, last) is null)
            {
                continue;
            }

            var runId = await WhatsAppLedger.StartRunAsync(deps.Db, reminder, dryRun: false, triggeredBy: null, now, ct);
            runs.Add(await WhatsAppRunner.ExecuteAsync(deps, runId, reminder.Id, dryRun: false, ct));
        }
    }
}

/// <summary>
/// WA-R12: a run an admin asks for. The domain method the "Run now" route calls; the worker carries it out on its next tick. Node: <c>server.js</c> <c>/run-weekly</c> (:87): the reminder must exist (400) and be switched on (409),
/// and no other run may be in progress (409).
/// </summary>
internal static class ReminderRuns
{
    public const string NotFound = "reminder_not_found";
    public const string SwitchedOff = "reminder_switched_off";
    public const string Busy = "run_in_progress";

    /// <summary>
    /// Records a run with status <c>queued</c>, <c>triggered_by</c> the admin's member token and the reminder's settings as they are now, and returns its id. Nothing is sent here. The failure is one of
    /// <see cref="NotFound"/>, <see cref="SwitchedOff"/> or <see cref="Busy"/> (a run is queued or running). Deviation: Node's 409 for "in progress" was its own in-memory flag; this one is the ledger, so it also sees another process's run.
    /// </summary>
    public static async Task<Result<long>> RequestRunAsync(NpgsqlDataSource db, TimeProvider clock, int reminderId, bool dryRun, int triggeredByToken, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        var reminder = await WhatsAppLedger.ReminderAsync(db, reminderId, ct);
        if (reminder is null)
        {
            return Result.Fail<long>(NotFound);
        }

        if (!reminder.Enabled)
        {
            return Result.Fail<long>(SwitchedOff);
        }

        var id = await WhatsAppLedger.QueueRunAsync(db, reminder, dryRun, triggeredByToken, clock.GetUtcNow(), ct);
        return id is { } queued ? Result.Ok(queued) : Result.Fail<long>(Busy);
    }
}
