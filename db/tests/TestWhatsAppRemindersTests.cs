using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;
using Tsr.Notifications.Api;
using Tsr.Notifications.Api.Domain;
using Tsr.Notifications.Api.Workers;

namespace Tsr.Db.Tests;

/// <summary>
/// The WhatsApp reminder worker (WA-R4 to WA-R9, R12) against a real database as the limited role, with a FAKE gateway and a FAKE report and a fixed clock: a tick is called directly, never the timer loop.
/// Nothing is sent anywhere. Numbers are invented (+9100000000nn). The clock starts on Thursday 2026-12-10 18:05 UTC; the reminder is Thursday 18:00 UTC.
/// </summary>
public sealed class TestWhatsAppRemindersTests
{
    private const int Admin = 900001;

    private static readonly string[] OnlyTwo = ["910000000002"];
    private static readonly string[] OneAndThree = ["One.", "Three."];
    private static readonly string[] FreshOnly = ["Fresh one."];

    private sealed class FakeGateway : INotifier
    {
        public bool Connected { get; set; } = true;

        public Func<string, NotifierAnswer> Decide { get; set; } = _ => new NotifierAnswer(200, """{"ok":true}""");

        /// <summary>When set, the first send waits for it (a test holds a run in flight).</summary>
        public TaskCompletionSource? Hold { get; set; }

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<(string Mobile, string Text)> Sent { get; } = new();

        public Task<NotifierAnswer> StatusAsync(CancellationToken ct) =>
            Task.FromResult(new NotifierAnswer(200, Connected ? """{"connected":true}""" : """{"connected":false}"""));

        public async Task<NotifierAnswer> SendAsync(string mobile, string text, CancellationToken ct)
        {
            Sent.Enqueue((mobile, text));
            Started.TrySetResult();
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(ct);
            }

            return Decide(mobile);
        }

        public Task<NotifierAnswer> QrAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<NotifierAnswer> RelinkAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<NotifierAnswer> LogoutAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeReport : IConductionReport
    {
        public List<ConductionMessage> Messages { get; } = [];

        public ConductionQuery? Asked { get; private set; }

        /// <summary>What a read for one teacher (the re-read just before a send) answers instead of that teacher's entries in <see cref="Messages"/>.</summary>
        public Dictionary<int, List<ConductionMessage>> Fresh { get; } = [];

        /// <summary>The teachers whose re-read throws, with text that must never reach the ledger.</summary>
        public HashSet<int> Broken { get; } = [];

        public Task<Tsr.Shared.Api.Result<IReadOnlyList<ConductionMessage>>> ReadAsync(ConductionQuery query, CancellationToken ct)
        {
            if (query.TeacherToken is { } teacher)
            {
                if (Broken.Contains(teacher))
                {
                    throw new InvalidOperationException("select secret from classes 910000000002");
                }

                IReadOnlyList<ConductionMessage> again = Fresh.TryGetValue(teacher, out var fresh) ? [.. fresh] : [.. Messages.Where(m => m.TeacherToken == teacher)];
                return Task.FromResult(Tsr.Shared.Api.Result.Ok(again));
            }

            Asked = query;
            IReadOnlyList<ConductionMessage> messages = [.. Messages];
            return Task.FromResult(Tsr.Shared.Api.Result.Ok(messages));
        }
    }

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class CaptureLog : ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception));
    }

    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2026-12-10T18:05:00+00:00", CultureInfo.InvariantCulture);

    private FakeGateway gateway = null!;
    private FakeReport report = null!;
    private MovableClock clock = null!;
    private CaptureLog log = null!;
    private WebApplicationFactory<Program> factory = null!;
    private int reminder;

    [SetUp]
    public async Task SeedAsync()
    {
        gateway = new FakeGateway();
        report = new FakeReport();
        clock = new MovableClock(T0);
        log = new CaptureLog();
        await TestDatabase.ExecuteAsync("truncate notifications.notifier_runs, notifications.notifier_reminders restart identity cascade");
        reminder = await AddReminderAsync("Wa Test Gents", weekday: 4, time: "18:00", zone: "UTC");
        report.Messages.Add(new ConductionMessage("Teacher One", "+910000000001", 3, "Salaam, three classes are missing."));
        factory = TestApi.Create();
    }

    [TearDown]
    public void Stop() => factory.Dispose();

    private ReminderDeps Deps(IConductionReport? useReport = null, string zone = "Asia/Kolkata", TimeSpan? pause = null)
    {
        using var scope = factory.Services.CreateScope();
        return new ReminderDeps(scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>(), gateway, useReport ?? report, clock, zone, pause ?? TimeSpan.Zero, log);
    }

    private static async Task<int> AddReminderAsync(string name, int? weekday, string? time, string zone, int schedule = 1, int enabled = 1, int leeway = 3) =>
        await TestDatabase.ScalarAsync<int>(
            "insert into notifications.notifier_reminders (name, gender, city, levels, lang, leeway_days, timezone, weekday, send_time, schedule_on, enabled) values "
            + $"('{name}', 'gents', 'Testville', 'BILAL', 'english', {leeway}, '{zone}', {(weekday is null ? "null" : weekday.Value.ToString(CultureInfo.InvariantCulture))}, {(time is null ? "null" : "'" + time + "'")}, {schedule}, {enabled}) returning id",
            TestDatabase.OwnerConnection);

    private static string At(DateTimeOffset value) => "'" + value.ToString("O", CultureInfo.InvariantCulture) + "'";

    private static async Task<long> AddRunAsync(int reminderId, string status, DateTimeOffset started, int? triggeredBy = null, int dry = 0, string? toDate = null, string? error = null) =>
        await TestDatabase.ScalarAsync<long>(
            "insert into notifications.notifier_runs (reminder_id, started_at, status, triggered_by, dry_run, to_date, error_message) values "
            + $"({reminderId}, {At(started)}, '{status}', {(triggeredBy is null ? "null" : triggeredBy.Value.ToString(CultureInfo.InvariantCulture))}, {dry}, {(toDate is null ? "null" : "'" + toDate + "'")}, {(error is null ? "null" : "'" + error + "'")}) returning id",
            TestDatabase.OwnerConnection);

    private static Task AddMessageAsync(long runId, string mobile, string status, DateTimeOffset sentAt) =>
        TestDatabase.ExecuteAsync($"insert into notifications.notifier_sent_messages (run_id, teacher_mobile, status, sent_at) values ({runId}, '{mobile}', '{status}', {At(sentAt)})");

    private static async Task<Dictionary<string, string?>> RunRowAsync(long id) =>
        (await TestDatabase.RowAsync($"select status::text as status, sent_count, skipped_count, failed_count, error_message::text as error, triggered_by, dry_run, from_date::text as from_date, to_date::text as to_date, finished_at is not null as finished from notifications.notifier_runs where id = {id}"))!;

    private static Task<string?> MessagesAsync(long runId, string column) =>
        TestDatabase.ScalarAsync<string?>($"select string_agg(coalesce({column}::text, '-'), '|' order by id) from notifications.notifier_sent_messages where run_id = {runId}", TestDatabase.OwnerConnection);

    private static Task<long> RunCountAsync() => TestDatabase.ScalarAsync<long>("select count(*) from notifications.notifier_runs", TestDatabase.OwnerConnection);

    [Test]
    public async Task A_due_reminder_sends_once_and_not_again_in_the_same_slot()
    {
        var first = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);
        clock.Now = T0.AddMinutes(1);
        var second = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        var run = first.Runs.Single();
        Assert.That(run.Status, Is.EqualTo("completed"));
        Assert.That(second.Runs, Is.Empty);
        Assert.That(gateway.Sent.Single().Mobile, Is.EqualTo("910000000001"));
        var row = await RunRowAsync(run.RunId);
        Assert.That((row["status"], row["sent_count"], row["triggered_by"], row["finished"]), Is.EqualTo(("completed", "1", (string?)null, "true")));
        Assert.That(await MessagesAsync(run.RunId, "status"), Is.EqualTo("sent"));
        Assert.That(string.Join('\n', log.Lines), Does.Not.Contain("910000000001").And.Not.Contain("Salaam"));
    }

    [Test]
    public async Task A_reminder_that_is_not_due_starts_nothing()
    {
        clock.Now = T0.AddHours(3);

        var tick = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        Assert.That(tick.Runs, Is.Empty);
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_manual_run_after_the_slot_does_not_stop_the_scheduled_one()
    {
        await AddRunAsync(reminder, "completed", T0.AddMinutes(-4), triggeredBy: Admin);
        await AddRunAsync(reminder, "completed", T0.AddMinutes(-4), dry: 1);

        var tick = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        Assert.That(tick.Runs, Has.Count.EqualTo(1), "an admin's run and a dry run are not the slot's scheduled run");
    }

    [Test]
    public async Task A_number_already_sent_to_today_is_skipped_but_yesterday_does_not_count()
    {
        // Today in Asia/Kolkata (the default zone) is 2026-12-10 from 18:30 UTC on 2026-12-09 to 18:30 UTC on 2026-12-10.
        report.Messages.Add(new ConductionMessage("Teacher Two", "+910000000002", 1, "Salaam two."));
        var earlier = await AddRunAsync(reminder, "completed", T0.AddDays(-1), triggeredBy: Admin);
        await AddMessageAsync(earlier, "910000000001", "sent", DateTimeOffset.Parse("2026-12-10T02:00:00Z", CultureInfo.InvariantCulture));
        await AddMessageAsync(earlier, "910000000002", "sent", DateTimeOffset.Parse("2026-12-09T18:29:00Z", CultureInfo.InvariantCulture));

        var tick = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        var run = tick.Runs.Single();
        Assert.That((run.Sent, run.Skipped, run.Failed), Is.EqualTo((1, 1, 0)));
        Assert.That(gateway.Sent.Select(s => s.Mobile), Is.EqualTo(OnlyTwo));
        Assert.That(await MessagesAsync(run.RunId, "status"), Is.EqualTo("skipped|sent"));
    }

    [Test]
    public async Task A_teacher_whose_forms_were_filled_after_the_report_was_read_is_not_sent_the_reminder()
    {
        report.Messages.Clear();
        report.Messages.Add(new ConductionMessage("Teacher One", "+910000000001", 3, "Old one.", TeacherToken: 11));
        report.Messages.Add(new ConductionMessage("Teacher Two", "+910000000002", 1, "Old two.", TeacherToken: 12));
        report.Fresh[11] = [];

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That(gateway.Sent.Select(s => s.Mobile), Is.EqualTo(OnlyTwo));
        Assert.That((run.Sent, run.Skipped, run.Failed), Is.EqualTo((1, 1, 0)));
        Assert.That(await MessagesAsync(run.RunId, "status"), Is.EqualTo("skipped|sent"));
    }

    [Test]
    public async Task A_teacher_with_forms_still_pending_is_sent_the_text_read_just_before_the_send()
    {
        report.Messages.Clear();
        report.Messages.Add(new ConductionMessage("Teacher One", "+910000000001", 3, "Old one.", TeacherToken: 11));
        report.Fresh[11] = [new ConductionMessage("Teacher One", "+910000000001", 2, "Fresh one.", TeacherToken: 11)];

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That(gateway.Sent.Select(s => s.Text), Is.EqualTo(FreshOnly));
        Assert.That(run.Sent, Is.EqualTo(1));
    }

    [Test]
    public async Task A_re_read_that_fails_for_one_teacher_records_that_teacher_failed_and_the_run_goes_on()
    {
        report.Messages.Clear();
        report.Messages.Add(new ConductionMessage("Teacher One", "+910000000001", 1, "One.", TeacherToken: 11));
        report.Messages.Add(new ConductionMessage("Teacher Two", "+910000000002", 1, "Two.", TeacherToken: 12));
        report.Messages.Add(new ConductionMessage("Teacher Three", "+910000000003", 1, "Three.", TeacherToken: 13));
        report.Broken.Add(12);

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That(run.Status, Is.EqualTo("completed"));
        Assert.That((run.Sent, run.Skipped, run.Failed), Is.EqualTo((2, 0, 1)));
        Assert.That(gateway.Sent.Select(s => s.Text), Is.EqualTo(OneAndThree));
        Assert.That(await MessagesAsync(run.RunId, "status"), Is.EqualTo("sent|failed|sent"));
        var error = await MessagesAsync(run.RunId, "error");
        Assert.That(error, Does.Contain(WhatsAppRunner.RereadFailed).And.Not.Contain("secret").And.Not.Contain("9100000000"));
    }

    [Test]
    public async Task A_teacher_whose_number_changed_since_the_report_was_read_is_failed_with_its_own_reason_and_not_sent()
    {
        report.Messages.Clear();
        report.Messages.Add(new ConductionMessage("Teacher One", "+910000000001", 1, "Old.", TeacherToken: 11));
        report.Fresh[11] = [new ConductionMessage("Teacher One", "+910000000009", 1, "New.", TeacherToken: 11)];

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That(gateway.Sent, Is.Empty);
        Assert.That((run.Sent, run.Skipped, run.Failed), Is.EqualTo((0, 0, 1)));
        Assert.That(await MessagesAsync(run.RunId, "error"), Is.EqualTo(WhatsAppRunner.NumberChanged));
    }

    [Test]
    public async Task A_dry_run_sends_nothing_and_records_what_would_have_gone()
    {
        clock.Now = T0.AddHours(3);
        var request = await ReminderRuns.RequestRunAsync(Deps().Db, clock, reminder, dryRun: true, Admin, CancellationToken.None);

        var tick = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        Assert.That(request.IsSuccess, Is.True);
        Assert.That(gateway.Sent, Is.Empty);
        var run = tick.Runs.Single();
        Assert.That((run.Status, run.Sent), Is.EqualTo(("dry_run", 1)));
        Assert.That(await MessagesAsync(run.RunId, "status"), Is.EqualTo("dry_run"));
        var row = await RunRowAsync(run.RunId);
        Assert.That((row["dry_run"], row["triggered_by"]), Is.EqualTo(("1", Admin.ToString(CultureInfo.InvariantCulture))));
    }

    [Test]
    public async Task A_gateway_that_is_not_connected_or_fails_is_recorded_as_a_failed_message_with_its_error()
    {
        report.Messages.Add(new ConductionMessage("Teacher Two", "+910000000002", 1, "Two."));
        report.Messages.Add(new ConductionMessage("Teacher Three", "+910000000003", 1, "Three."));
        gateway.Decide = mobile => mobile switch
        {
            "910000000001" => new NotifierAnswer(409, """{"error":"WhatsApp not connected"}"""),
            "910000000002" => new NotifierAnswer(500, """{"error":"send failed"}"""),
            _ => new NotifierAnswer(200, "{}"),
        };

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That((run.Status, run.Sent, run.Failed), Is.EqualTo(("completed", 1, 2)));
        Assert.That(await MessagesAsync(run.RunId, "status"), Is.EqualTo("failed|failed|sent"));
        Assert.That(await MessagesAsync(run.RunId, "error"), Is.EqualTo("WhatsApp not connected|send failed|-"));
    }

    [Test]
    public async Task A_gateway_that_says_not_connected_before_the_loop_fails_the_run_and_sends_nothing()
    {
        gateway.Connected = false;

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That(run.Status, Is.EqualTo("failed"));
        Assert.That(gateway.Sent, Is.Empty);
        Assert.That((await RunRowAsync(run.RunId))["error"], Is.EqualTo(WhatsAppRunner.NotConnected));
    }

    [Test]
    public async Task A_number_that_cannot_be_completed_is_a_failed_message_with_the_notifiers_text()
    {
        report.Messages.Clear();
        report.Messages.Add(new ConductionMessage("Teacher Nonumber", string.Empty, 2, "No number."));

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That((run.Status, run.Failed), Is.EqualTo(("completed", 1)));
        Assert.That(await MessagesAsync(run.RunId, "error"), Is.EqualTo(WhatsAppRunner.NoUsableNumber));
        Assert.That(gateway.Sent, Is.Empty);
    }

    [Test]
    public async Task A_run_still_running_that_no_process_holds_is_failed_with_what_it_had_recorded()
    {
        var stale = await AddRunAsync(reminder, "running", T0.AddHours(-5), triggeredBy: Admin);
        await AddMessageAsync(stale, "910000000009", "sent", T0.AddHours(-5));

        var tick = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        Assert.That(tick.Recovered, Is.EqualTo(1));
        var row = await RunRowAsync(stale);
        Assert.That((row["status"], row["sent_count"], row["finished"]), Is.EqualTo(("failed", "1", "true")));
        Assert.That(row["error"], Is.EqualTo(WhatsAppReminders.StaleText));
    }

    [Test]
    public async Task Two_ticks_at_once_send_once_and_the_second_does_not_touch_the_run_in_flight()
    {
        gateway.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);
        await gateway.Started.Task.WaitAsync(TimeSpan.FromSeconds(30));

        var second = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);
        gateway.Hold.SetResult();
        var finished = await first;

        Assert.That(second.Busy, Is.True);
        Assert.That(second.Recovered, Is.Zero, "a run in flight is not stale");
        Assert.That(gateway.Sent, Has.Count.EqualTo(1));
        Assert.That(finished.Runs.Single().Status, Is.EqualTo("completed"));
        Assert.That(await RunCountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_requested_run_is_queued_then_carried_out_by_the_next_tick_and_a_second_request_waits_its_turn()
    {
        clock.Now = T0.AddHours(3);

        var request = await ReminderRuns.RequestRunAsync(Deps().Db, clock, reminder, dryRun: false, Admin, CancellationToken.None);
        var again = await ReminderRuns.RequestRunAsync(Deps().Db, clock, reminder, dryRun: false, Admin, CancellationToken.None);

        Assert.That(request.IsSuccess, Is.True);
        Assert.That(again.Error, Is.EqualTo(ReminderRuns.Busy));
        Assert.That((await RunRowAsync(request.Value))["status"], Is.EqualTo("queued"));
        Assert.That(gateway.Sent, Is.Empty, "requesting sends nothing");

        var tick = await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None);

        var run = tick.Runs.Single();
        Assert.That(run.RunId, Is.EqualTo(request.Value));
        var row = await RunRowAsync(run.RunId);
        Assert.That((row["status"], row["triggered_by"], row["sent_count"]), Is.EqualTo(("completed", Admin.ToString(CultureInfo.InvariantCulture), "1")));
    }

    [Test]
    public async Task A_request_for_a_reminder_that_is_missing_or_switched_off_is_refused()
    {
        var off = await AddReminderAsync("Wa Test Off", 4, "18:00", "UTC", enabled: 0);

        Assert.That((await ReminderRuns.RequestRunAsync(Deps().Db, clock, 99999, false, Admin, CancellationToken.None)).Error, Is.EqualTo(ReminderRuns.NotFound));
        Assert.That((await ReminderRuns.RequestRunAsync(Deps().Db, clock, off, false, Admin, CancellationToken.None)).Error, Is.EqualTo(ReminderRuns.SwitchedOff));
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_rewind_marker_anchors_the_window_and_the_report_is_asked_for_the_reminders_filters()
    {
        // today (UTC) 2026-12-10, leeway 3: to 2026-12-07, standard from 2026-11-28; the marker ended 2026-11-20, so from is 2026-11-21.
        await AddRunAsync(reminder, "completed", T0.AddDays(-20), triggeredBy: Admin, toDate: "2026-11-20", error: "Rewind marker: test");

        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        var row = await RunRowAsync(run.RunId);
        Assert.That((row["from_date"], row["to_date"]), Is.EqualTo(("2026-11-21", "2026-12-07")));
        Assert.That(report.Asked, Is.EqualTo(new ConductionQuery("gents", "english", "BILAL", 3, "Testville", null, new DateOnly(2026, 11, 21), new DateOnly(2026, 12, 7))));
    }

    [Test]
    public async Task Without_a_report_supplied_the_run_fails_with_a_clear_text()
    {
        var run = (await WhatsAppReminders.TickAsync(Deps(new NoConductionReport()), CancellationToken.None)).Runs.Single();

        Assert.That(run.Status, Is.EqualTo("failed"));
        Assert.That((await RunRowAsync(run.RunId))["error"], Does.Contain("report is not supplied"));
        Assert.That(gateway.Sent, Is.Empty);
    }

    [Test]
    public async Task A_reminder_with_an_unknown_zone_is_never_due_and_a_requested_run_of_it_fails_with_a_clear_text()
    {
        var odd = await AddReminderAsync("Wa Test Odd Zone", 4, "18:00", "Nowhere/Land");
        await TestDatabase.ExecuteAsync($"delete from notifications.notifier_reminders where id = {reminder}");
        clock.Now = T0.AddHours(3);

        var request = await ReminderRuns.RequestRunAsync(Deps().Db, clock, odd, false, Admin, CancellationToken.None);
        var run = (await WhatsAppReminders.TickAsync(Deps(), CancellationToken.None)).Runs.Single();

        Assert.That(run.RunId, Is.EqualTo(request.Value));
        Assert.That(run.Status, Is.EqualTo("failed"));
        Assert.That((await RunRowAsync(run.RunId))["error"], Does.Contain("time zone"));
    }

    [Test]
    public async Task The_database_holds_at_most_one_queued_run_and_a_second_request_is_refused_not_thrown()
    {
        var first = await ReminderRuns.RequestRunAsync(Deps().Db, clock, reminder, dryRun: false, Admin, CancellationToken.None);

        var direct = await Assert.ThrowsAsync<PostgresException>(() => AddRunAsync(reminder, "queued", T0));
        var again = await ReminderRuns.RequestRunAsync(Deps().Db, clock, reminder, dryRun: false, Admin, CancellationToken.None);

        Assert.That(first.IsSuccess, Is.True);
        Assert.That(direct!.SqlState, Is.EqualTo(PostgresErrorCodes.UniqueViolation));
        Assert.That(again.IsSuccess, Is.False);
    }

    [Test]
    public async Task Queueing_at_the_ledger_level_answers_null_when_the_unique_index_refuses_the_insert()
    {
        var row = (await WhatsAppLedger.ReminderAsync(Deps().Db, reminder, CancellationToken.None))!;
        await TestDatabase.ExecuteAsync($"insert into notifications.notifier_runs (reminder_id, started_at, status) values ({reminder}, now(), 'queued')");

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => WhatsAppLedger.QueueRunAsync(Deps().Db, row, false, Admin, T0, CancellationToken.None)));

        Assert.That(answers, Is.All.Null);
        Assert.That(await TestDatabase.ScalarAsync<long>("select count(*) from notifications.notifier_runs where status = 'queued'", TestDatabase.OwnerConnection), Is.EqualTo(1));
    }

    [Test]
    public async Task The_pause_is_awaited_after_a_message_that_went_out_and_not_after_a_failed_or_skipped_one()
    {
        var pause = TimeSpan.FromMilliseconds(800);
        var sent = await TickTimedAsync(pause);
        Assert.That(sent.Status, Is.EqualTo("completed"));
        Assert.That(sent.Elapsed, Is.GreaterThanOrEqualTo(TimeSpan.FromMilliseconds(700)), "a sent message is followed by the pause");

        await TestDatabase.ExecuteAsync("truncate notifications.notifier_runs restart identity cascade");
        gateway.Decide = _ => new NotifierAnswer(500, """{"error":"down"}""");
        var failed = await TickTimedAsync(pause);
        Assert.That(failed.Elapsed, Is.LessThan(pause), "a failed message is not followed by the pause");

        await TestDatabase.ExecuteAsync("truncate notifications.notifier_runs restart identity cascade");
        var earlier = await AddRunAsync(reminder, "completed", T0.AddDays(-1), triggeredBy: Admin);
        await AddMessageAsync(earlier, "910000000001", "sent", DateTimeOffset.Parse("2026-12-10T02:00:00Z", CultureInfo.InvariantCulture));
        var skipped = await TickTimedAsync(pause);
        Assert.That(skipped.Elapsed, Is.LessThan(pause), "a skipped message is not followed by the pause");
    }

    private async Task<(string Status, TimeSpan Elapsed)> TickTimedAsync(TimeSpan pause)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var tick = await WhatsAppReminders.TickAsync(Deps(pause: pause), CancellationToken.None);
        watch.Stop();
        return (tick.Runs.Single().Status, watch.Elapsed);
    }
}
