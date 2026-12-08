using Npgsql;
using Tsr.Notifications.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Workers;

/// <summary>
/// The SQL of the admin routes over the reminder tables (the six /admin/whatsapp/* routes that are not link routes): Node <c>notifier/db.js</c> <c>getReminders</c>, <c>updateReminder</c>, <c>getRecentRuns</c>, <c>getRunById</c>,
/// <c>getRunMessages</c> and the <c>/send-test</c> record. The run requests themselves are <see cref="ReminderRuns"/>. Every statement is bounded and prepared; times written here come from the caller's clock.
/// </summary>
internal static class WhatsAppAdminLedger
{
    public const int DefaultRuns = 10;
    public const int MostRuns = 100;
    public const int MostMessages = 5000;

    public static Task<List<ReminderRow>> AllRemindersAsync(NpgsqlDataSource db, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select id as "Id", name as "Name", type as "Type", gender as "Gender", city as "City", country as "Country", levels as "Levels", lang as "Lang",
                   leeway_days as "Leeway", timezone as "Timezone", weekday as "Weekday", send_time as "SendTime", schedule_on <> 0 as "ScheduleOn", enabled <> 0 as "Enabled",
                   updated_by as "UpdatedBy", updated_at as "UpdatedAt"
            from notifications.notifier_reminders order by id limit {WhatsAppLedger.MaxReminders}
            """,
            WhatsAppLedger.ReadReminder,
            ct);

    /// <summary>
    /// db.js updateReminder (:35) as one fixed statement: a column keeps its value unless its field was given. The caller has checked that something was given (Node writes nothing, and leaves
    /// <c>updated_by</c> and <c>updated_at</c> alone, when no field is allowed). Returns false when the reminder is gone.
    /// </summary>
    public static async Task<bool> UpdateReminderAsync(NpgsqlDataSource db, int id, ReminderEdit edit, int token, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await db.ExecuteAsync(
            $"""
            update notifications.notifier_reminders set
                gender = case when {edit.Gender.Set} then {edit.Gender.Value}::citext else gender end,
                city = case when {edit.City.Set} then {edit.City.Value}::citext else city end,
                country = case when {edit.Country.Set} then {edit.Country.Value}::citext else country end,
                levels = case when {edit.Levels.Set} then {edit.Levels.Value}::citext else levels end,
                lang = case when {edit.Lang.Set} then {edit.Lang.Value}::citext else lang end,
                leeway_days = case when {edit.LeewayDays.Set} then {edit.LeewayDays.Value} else leeway_days end,
                timezone = case when {edit.Timezone.Set} then {edit.Timezone.Value}::citext else timezone end,
                weekday = case when {edit.Weekday.Set} then {edit.Weekday.Value} else weekday end,
                send_time = case when {edit.SendTime.Set} then {edit.SendTime.Value} else send_time end,
                schedule_on = case when {edit.ScheduleOn.Set} then {edit.ScheduleOn.Value} else schedule_on end,
                enabled = case when {edit.Enabled.Set} then {edit.Enabled.Value} else enabled end,
                updated_by = {token}, updated_at = {now}
            where id = {id}
            """,
            ct);
        return rows > 0;
    }

    /// <summary>
    /// db.js getRecentRuns (:111): newest first, rewind markers (an admin's bookkeeping rows) left out, optionally one reminder's. <paramref name="limit"/> is the digits the caller passed (null, or 0, is the default of 10; over 100 is 100).
    /// The list carries no error text (the notifier's list did not select it).
    /// </summary>
    public static Task<List<RunRow>> RecentRunsAsync(NpgsqlDataSource db, long? limit, long? reminderId, CancellationToken ct)
    {
        var take = (int)Math.Clamp(limit is null or 0 ? DefaultRuns : limit.Value, 1, MostRuns);
        return db.ListAsync(
            $"""
            select id as "Id", reminder_id as "ReminderId", from_date::text as "From", to_date::text as "To", status::text as "Status", sent_count as "Sent", skipped_count as "Skipped",
                   failed_count as "Failed", dry_run <> 0 as "DryRun", null::text as "Error", started_at as "StartedAt", finished_at as "FinishedAt"
            from notifications.notifier_runs
            where (error_message is null or error_message not like 'Rewind marker%') and ({reminderId} is null or reminder_id = {reminderId})
            order by id desc limit {take}
            """,
            ReadRun,
            ct);
    }

    /// <summary>db.js getRunById (:177): one run with its error text, or null.</summary>
    public static async Task<RunRow?> RunAsync(NpgsqlDataSource db, long id, CancellationToken ct)
    {
        var rows = await db.ListAsync(
            $"""
            select id as "Id", reminder_id as "ReminderId", from_date::text as "From", to_date::text as "To", status::text as "Status", sent_count as "Sent", skipped_count as "Skipped",
                   failed_count as "Failed", dry_run <> 0 as "DryRun", error_message::text as "Error", started_at as "StartedAt", finished_at as "FinishedAt"
            from notifications.notifier_runs where id = {id}
            """,
            ReadRun,
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>db.js getRunMessages (:208): the run's messages in the order they were recorded (at most <see cref="MostMessages"/>).</summary>
    public static Task<List<MessageRow>> MessagesAsync(NpgsqlDataSource db, long runId, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select teacher_mobile::text as "Mobile", teacher_name::text as "Name", total_missing as "Missing", message_excerpt::text as "Excerpt", status::text as "Status", error::text as "Error", sent_at as "SentAt"
            from notifications.notifier_sent_messages where run_id = {runId} order by id limit {MostMessages}
            """,
            r => new MessageRow(r.Text("Mobile"), r.TextOrNull("Name"), r.IntOrNull("Missing"), r.TextOrNull("Excerpt"), r.Text("Status"), r.TextOrNull("Error"), r.Instant("SentAt")),
            ct);

    /// <summary>True while a run is queued or running: the one-run-in-flight rule of the reminder runs, here also guarding the test message.</summary>
    public static async Task<bool> RunInFlightAsync(NpgsqlDataSource db, CancellationToken ct) =>
        await db.ScalarAsync<int>($"select 1 from notifications.notifier_runs where status in ('queued', 'running') limit 1", ct) is not null;

    /// <summary>
    /// server.js /send-test (:141): the record of a test message, written once the gateway has answered: a run of status <c>test</c> (already finished, so the worker's recovery never meets it) and its one message.
    /// One statement, so either both rows exist or neither. <paramref name="error"/> is null when the message went out.
    /// </summary>
    public static async Task<long> RecordTestAsync(NpgsqlDataSource db, int token, string mobile, string text, string? error, DateTimeOffset now, CancellationToken ct)
    {
        var sent = error is null;
        var sentCount = sent ? 1 : 0;
        var failedCount = sent ? 0 : 1;
        var excerpt = WhatsAppLedger.Cut(text, 500);
        var messageStatus = sent ? "sent" : RunStatus.Failed;
        var rows = await db.ListAsync(
            $"""
            with run as (
                insert into notifications.notifier_runs (started_at, finished_at, dry_run, triggered_by, status, sent_count, skipped_count, failed_count, error_message)
                values ({now}, {now}, 0, {token}, 'test', {sentCount}, 0, {failedCount}, {error})
                returning id
            )
            insert into notifications.notifier_sent_messages (run_id, teacher_mobile, message_excerpt, status, error, sent_at)
            select id, {mobile}, {excerpt}, {messageStatus}, {error}, {now} from run
            returning run_id as "RunId"
            """,
            r => r.Long("RunId"),
            ct);
        return rows.Single();
    }

    private static RunRow ReadRun(DbRow r) => new(
        r.Long("Id"), r.IntOrNull("ReminderId"), r.TextOrNull("From"), r.TextOrNull("To"), r.Text("Status"), r.Int("Sent"), r.Int("Skipped"), r.Int("Failed"),
        r.Bool("DryRun"), r.TextOrNull("Error"), r.Instant("StartedAt"), r.InstantOrNull("FinishedAt"));
}
