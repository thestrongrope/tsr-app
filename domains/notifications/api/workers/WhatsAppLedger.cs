using Npgsql;
using Tsr.Notifications.Api.Domain;

namespace Tsr.Notifications.Api.Workers;

/// <summary>
/// The SQL of the WhatsApp reminder runs (the run ledger): <c>notifier_reminders</c>, <c>notifier_runs</c>, <c>notifier_sent_messages</c>. Node: <c>notifier/db.js</c> (the queries named at each member); PHP: <c>reminderschedule.php</c>.
/// Every time written here is the caller's clock, never the database's, so a test with a fixed clock sees one time source. A text value compared with a citext column is cast <c>::citext</c>.
/// </summary>
internal static class WhatsAppLedger
{
    /// <summary>The most scheduled reminders one tick looks at (the table holds a handful; the bound is a guard).</summary>
    public const int MaxReminders = 200;

    public static async Task<ReminderRow?> ReminderAsync(NpgsqlDataSource db, int id, CancellationToken ct)
    {
        var rows = await db.ListAsync(
            $"""
            select id as "Id", name as "Name", type as "Type", gender as "Gender", city as "City", country as "Country", levels as "Levels", lang as "Lang",
                   leeway_days as "Leeway", timezone as "Timezone", weekday as "Weekday", send_time as "SendTime", schedule_on <> 0 as "ScheduleOn", enabled <> 0 as "Enabled",
                   updated_by as "UpdatedBy", updated_at as "UpdatedAt"
            from notifications.notifier_reminders where id = {id}
            """,
            ReadReminder,
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>reminderschedule.php scheduledReminders (:127): the reminders switched on and scheduled, by id.</summary>
    public static Task<List<ReminderRow>> ScheduledAsync(NpgsqlDataSource db, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select id as "Id", name as "Name", type as "Type", gender as "Gender", city as "City", country as "Country", levels as "Levels", lang as "Lang",
                   leeway_days as "Leeway", timezone as "Timezone", weekday as "Weekday", send_time as "SendTime", schedule_on <> 0 as "ScheduleOn", enabled <> 0 as "Enabled",
                   updated_by as "UpdatedBy", updated_at as "UpdatedAt"
            from notifications.notifier_reminders where enabled = 1 and schedule_on = 1 order by id limit {MaxReminders}
            """,
            ReadReminder,
            ct);

    internal static ReminderRow ReadReminder(DbRow r) => new(
        r.Int("Id"), r.Text("Name"), r.Text("Type"), r.Text("Gender"), r.TextOrNull("City"), r.TextOrNull("Country"), r.Text("Levels"), r.Text("Lang"),
        r.Short("Leeway"), r.Text("Timezone"), r.ShortOrNull("Weekday"), r.TimeOrNull("SendTime"), r.Bool("ScheduleOn"), r.Bool("Enabled"), r.IntOrNull("UpdatedBy"), r.Instant("UpdatedAt"));

    /// <summary>reminderschedule.php lastScheduledRunStartedAt (:136): when the reminder's latest timer-started run began (no admin token, not a dry run, not a test message). A failed run counts: it stops a retry that week.</summary>
    public static Task<DateTimeOffset?> LastScheduledStartAsync(NpgsqlDataSource db, int reminderId, CancellationToken ct) =>
        db.ScalarAsync<DateTimeOffset>(
            $"""
            select max(started_at) from notifications.notifier_runs
            where reminder_id = {reminderId} and triggered_by is null and dry_run = 0 and status <> 'test'
            """,
            ct);

    /// <summary>db.js getLastToDate (:101): the <c>to_date</c> of the reminder's newest completed, non-dry run. A rewind marker (an admin-made completed row) is not filtered out: it anchors the window.</summary>
    public static Task<DateOnly?> LastToDateAsync(NpgsqlDataSource db, int reminderId, CancellationToken ct) =>
        db.ScalarAsync<DateOnly>(
            $"""
            select to_date from notifications.notifier_runs
            where reminder_id = {reminderId} and status = 'completed' and dry_run = 0 and to_date is not null
            order by id desc limit 1
            """,
            ct);

    /// <summary>db.js createRun (:57): a run row, status <c>running</c>, window not known yet (the run sets it), with the reminder's settings as they are now.</summary>
    public static async Task<long> StartRunAsync(NpgsqlDataSource db, ReminderRow reminder, bool dryRun, int? triggeredBy, DateTimeOffset now, CancellationToken ct)
    {
        var snapshot = reminder.Snapshot();
        var dry = (short)(dryRun ? 1 : 0);
        var rows = await db.ListAsync(
            $"""
            insert into notifications.notifier_runs (reminder_id, started_at, dry_run, triggered_by, settings_snapshot, status)
            values ({reminder.Id}, {now}, {dry}, {triggeredBy}, {snapshot}, 'running')
            returning id as "Id"
            """,
            r => r.Long("Id"),
            ct);
        return rows.Single();
    }

    /// <summary>
    /// A run an admin asked for: status <c>queued</c>, nothing sent. Inserted only when no run is queued or running (Node's "a run is already in progress" 409).
    /// The check and the insert are one statement, but under READ COMMITTED two requests can both pass it; the partial unique index <c>uq_notifier_runs_one_queued</c> then lets only one row be queued, and the loser's unique violation (23505) is answered as a refusal.
    /// A scheduled run starting at the same instant as a "Run now" is still possible and harmless: runs execute one after another under the run lock.
    /// Null when the insert was refused.
    /// </summary>
    public static async Task<long?> QueueRunAsync(NpgsqlDataSource db, ReminderRow reminder, bool dryRun, int triggeredBy, DateTimeOffset now, CancellationToken ct)
    {
        var snapshot = reminder.Snapshot();
        var dry = (short)(dryRun ? 1 : 0);
        try
        {
            return await InsertQueuedAsync(db, reminder, dry, triggeredBy, now, snapshot, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return null;
        }
    }

    private static async Task<long?> InsertQueuedAsync(NpgsqlDataSource db, ReminderRow reminder, short dry, int triggeredBy, DateTimeOffset now, string snapshot, CancellationToken ct)
    {
        var rows = await db.ListAsync(
            $"""
            insert into notifications.notifier_runs (reminder_id, started_at, dry_run, triggered_by, settings_snapshot, status)
            select {reminder.Id}, {now}, {dry}, {triggeredBy}, {snapshot}, 'queued'
            where not exists (select 1 from notifications.notifier_runs where status in ('queued', 'running'))
            returning id as "Id"
            """,
            r => r.Long("Id"),
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>The oldest queued run, now <c>running</c>, or null. Called only while the run lock is held, so no other process takes the same row.</summary>
    public static async Task<QueuedRun?> ClaimQueuedAsync(NpgsqlDataSource db, CancellationToken ct)
    {
        var rows = await db.ListAsync(
            $"""
            update notifications.notifier_runs set status = 'running'
            where id = (select id from notifications.notifier_runs where status = 'queued' order by id limit 1)
            returning id as "Id", reminder_id as "ReminderId", dry_run <> 0 as "DryRun"
            """,
            r => new QueuedRun(r.Long("Id"), r.IntOrNull("ReminderId"), r.Bool("DryRun")),
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>db.js updateRunWindow (:187).</summary>
    public static Task SetWindowAsync(NpgsqlDataSource db, long runId, SendWindow? window, ReminderRow reminder, CancellationToken ct)
    {
        var snapshot = reminder.Snapshot();
        if (window is not { } span)
        {
            return db.ExecuteAsync($"update notifications.notifier_runs set from_date = null, to_date = null, settings_snapshot = {snapshot} where id = {runId}", ct);
        }

        var from = span.From;
        var to = span.To;
        return db.ExecuteAsync($"update notifications.notifier_runs set from_date = {from}, to_date = {to}, settings_snapshot = {snapshot} where id = {runId}", ct);
    }

    /// <summary>db.js finishRun (:72).</summary>
    public static Task FinishAsync(NpgsqlDataSource db, long runId, string status, RunCounts counts, string? error, DateTimeOffset now, CancellationToken ct) =>
        db.ExecuteAsync(
            $"""
            update notifications.notifier_runs
            set finished_at = {now}, status = {status}, sent_count = {counts.Sent}, skipped_count = {counts.Skipped}, failed_count = {counts.Failed}, error_message = {error}
            where id = {runId}
            """,
            ct);

    /// <summary>db.js recordMessage (:87). The excerpt is the first 500 characters of the message; the report carries no member token, so none is stored.</summary>
    public static Task RecordMessageAsync(NpgsqlDataSource db, long runId, string mobile, string? name, int? totalMissing, string? message, string status, string? error, DateTimeOffset now, CancellationToken ct)
    {
        var excerpt = Cut(message, 500);
        var cutName = Cut(name, 150);
        return db.ExecuteAsync(
            $"""
            insert into notifications.notifier_sent_messages (run_id, teacher_mobile, teacher_name, total_missing, message_excerpt, status, error, sent_at)
            values ({runId}, {mobile}, {cutName}, {totalMissing}, {excerpt}, {status}, {error}, {now})
            """,
            ct);
    }

    /// <summary>db.js isMobileSentToday (:150): a <c>sent</c> row for this number, from any run, within [start, end).</summary>
    public static async Task<bool> SentBetweenAsync(NpgsqlDataSource db, string mobile, DateTimeOffset start, DateTimeOffset end, CancellationToken ct) =>
        await db.ScalarAsync<int>(
            $"""
            select 1 from notifications.notifier_sent_messages
            where teacher_mobile = {mobile}::citext and status = 'sent' and sent_at >= {start} and sent_at < {end}
            limit 1
            """,
            ct) is not null;

    /// <summary>
    /// WA-R9: every run still <c>running</c> is failed with <paramref name="error"/>. Called only while the run lock is held, so a run still <c>running</c> belongs to no process. Its counts are read from the messages already recorded
    /// (dry-run rows count as sent, as a run counts them), so an admin sees what went out before the process stopped. Returns how many runs it failed.
    /// </summary>
    public static Task<int> FailStaleAsync(NpgsqlDataSource db, string error, DateTimeOffset now, CancellationToken ct) =>
        db.ExecuteAsync(
            $"""
            update notifications.notifier_runs r
            set status = 'failed', finished_at = {now}, error_message = {error},
                sent_count = (select count(*) from notifications.notifier_sent_messages m where m.run_id = r.id and m.status in ('sent', 'dry_run')),
                skipped_count = (select count(*) from notifications.notifier_sent_messages m where m.run_id = r.id and m.status = 'skipped'),
                failed_count = (select count(*) from notifications.notifier_sent_messages m where m.run_id = r.id and m.status = 'failed')
            where r.status = 'running'
            """,
            ct);

    // JavaScript's substring(0, n) counts UTF-16 units; cut so a surrogate pair is never split.
    internal static string? Cut(string? text, int max)
    {
        if (text is null || text.Length <= max)
        {
            return text;
        }

        return char.IsHighSurrogate(text[max - 1]) ? text[..(max - 1)] : text[..max];
    }
}

/// <summary>What a run counted. A dry run counts the messages it would have sent under <see cref="Sent"/> (weekly-job.js :56).</summary>
internal sealed class RunCounts
{
    public int Sent { get; set; }

    public int Skipped { get; set; }

    public int Failed { get; set; }
}
