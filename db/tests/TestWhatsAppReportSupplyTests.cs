using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NUnit.Framework;
using Tsr.Notifications.Api.Domain;
using Tsr.Notifications.Api.Workers;

namespace Tsr.Db.Tests;

/// <summary>
/// WA-R5 end to end: the report a WhatsApp reminder run reads is the one classes supplies through the seam, and it is the SAME answer the HTTP route
/// <c>GET /reports/missing-conduction</c> gives for the same settings. The host's own <see cref="IConductionReport"/> is resolved from its container (a hand-made adapter would prove nothing about the wiring).
/// Nothing is sent anywhere: the gateway is a stub. Window 2025-12-01 to 2025-12-14 (every class meets on Mondays, so 1 and 8 December are expected); numbers and names are invented.
/// </summary>
public sealed class TestWhatsAppReportSupplyTests
{
    private const string Key = "synthetic-test-report-key-not-a-secret-0001";
    private const int Admin = 903501;
    private const int T1 = 903511;
    private const int T2 = 903512;
    private const int T4 = 903514;
    private const string Filters = "gender=gents&lang=english&levels=MIQDAD&city=Rmcity";

    private sealed class StubGateway : INotifier
    {
        public ConcurrentQueue<(string Mobile, string Text)> Sent { get; } = new();

        public Task<NotifierAnswer> StatusAsync(CancellationToken ct) => Task.FromResult(new NotifierAnswer(200, """{"connected":true}"""));

        public Task<NotifierAnswer> SendAsync(string mobile, string text, CancellationToken ct)
        {
            Sent.Enqueue((mobile, text));
            return Task.FromResult(new NotifierAnswer(200, """{"ok":true}"""));
        }

        public Task<NotifierAnswer> QrAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<NotifierAnswer> RelinkAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<NotifierAnswer> LogoutAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private MembershipTestKit keyed = null!;
    private WebApplicationFactory<Program> factory = null!;

    [OneTimeSetUp]
    public void Start()
    {
        keyed = new MembershipTestKit("TSR_REPORT_API_KEY", Key);
        factory = TestApi.Create();
    }

    [OneTimeTearDown]
    public void Stop()
    {
        keyed.Dispose();
        factory.Dispose();
    }

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes, notifications.notifier_runs, notifications.notifier_reminders restart identity cascade");
        await MembershipTestKit.AddMemberAsync(Admin, "Ws Admin", "1");
        foreach (var (token, name, mobile, country) in new[]
        {
            (T1, "Ws Teacher One", "9000000001", "India"),
            (T2, "Ws Teacher Two", "12345", "India"),
            (T4, "Ws Teacher Four", "00 44 7700 900004", "Kenya"),
        })
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
            await TestDatabase.ExecuteAsync($"update membership.member_profiles set mobile = {MembershipTestKit.Quote(mobile)}, country = {MembershipTestKit.Quote(country)} where user_id = (select id from identity.users where token = {token})");
        }

        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, status, created_by) values "
            + Row(9971, "WS-1", T1, "Rmcity") + ", " + Row(9972, "WS-2", T2, "Rmcity") + ", " + Row(9973, "WS-3", T4, "Rmcity") + ", " + Row(9974, "WS-4", T1, "Othercity") + "; "
            + "insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) select id, 1, 18, 0, 'Asia/Kolkata', 1 from classes.classes; "
            + "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) values "
            + $"(9973, {T4}, '2025-12-01', 1, {T4})");
    }

    private static string Row(int id, string code, int teacher, string city) =>
        $"({id}, '{code}', 1, 'wslnk{id}', 'Ws {code}', 3, '2025-01-06', {teacher}, 1, 'Offline', '{city}', 'A', {Admin})";

    private static Task<int> AddDueReminderAsync(string zone = "UTC") =>
        TestDatabase.ScalarAsync<int>(
            "insert into notifications.notifier_reminders (name, gender, city, levels, lang, leeway_days, timezone, weekday, send_time, schedule_on, enabled) values "
            + $"('Ws Test Gents', 'gents', 'Rmcity', 'MIQDAD', 'english', 3, '{zone}', 3, '18:00', 1, 1) returning id",
            TestDatabase.OwnerConnection);

    private static Task AddRewindMarkerAsync(int reminder) =>
        TestDatabase.ExecuteAsync(
            "insert into notifications.notifier_runs (reminder_id, started_at, status, triggered_by, dry_run, to_date, error_message) values "
            + $"({reminder}, '2025-12-01T00:00:00+00:00', 'completed', {Admin}, 0, '2025-11-30', 'Rewind marker: test')");

    private static ReminderDeps Deps(StubGateway gateway, IServiceScope scope) =>
        new(
            scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>(),
            gateway,
            scope.ServiceProvider.GetRequiredService<IConductionReport>(),
            new FixedClock(DateTimeOffset.Parse("2025-12-17T18:05:00+00:00", CultureInfo.InvariantCulture)),
            "UTC",
            TimeSpan.Zero,
            NullLogger.Instance);

    [Test]
    public async Task A_read_for_one_teacher_answers_only_that_teacher_with_the_token_the_run_asks_by()
    {
        using var scope = factory.Services.CreateScope();
        var report = scope.ServiceProvider.GetRequiredService<IConductionReport>();
        var window = new ConductionQuery("gents", "english", "MIQDAD", 3, "Rmcity", null, new DateOnly(2025, 12, 1), new DateOnly(2025, 12, 14));

        var everyone = (await report.ReadAsync(window, CancellationToken.None)).Value!;
        var one = (await report.ReadAsync(window with { TeacherToken = T2 }, CancellationToken.None)).Value!;
        var nobody = (await report.ReadAsync(window with { TeacherToken = Admin }, CancellationToken.None)).Value!;

        Assert.That(everyone.Select(m => m.TeacherToken), Is.EquivalentTo(new[] { T1, T2, T4 }));
        Assert.That(one.Select(m => m.TeacherToken), Is.EqualTo(new[] { T2 }));
        Assert.That(nobody, Is.Empty);
    }

    [Test]
    public async Task A_due_reminder_sends_through_the_gateway_the_messages_the_http_route_lists_for_the_same_settings()
    {
        var reminder = await AddDueReminderAsync();
        await AddRewindMarkerAsync(reminder);
        var route = await keyed.SendWithKeyAsync($"/reports/missing-conduction?{Filters}&from_date=2025-12-01&to_date=2025-12-14&leeway=3", Key);
        var expected = route.Json!["messages"]!.AsArray()
            .Select(m => (Mobile: ReminderMobile.Format(m!["teacher_mobile"]!.GetValue<string>()), Text: m["message"]!.GetValue<string>()))
            .Where(m => m.Mobile.Length > 0)
            .ToList();
        Assert.That(expected, Is.Not.Empty, route.Body + " the seeded classes must produce messages, or this test proves nothing");
        var gateway = new StubGateway();

        using var scope = factory.Services.CreateScope();
        var tick = await WhatsAppReminders.TickAsync(Deps(gateway, scope), CancellationToken.None);

        var run = tick.Runs.Single();
        Assert.That(run.Status, Is.EqualTo("completed"));
        Assert.That(gateway.Sent.OrderBy(s => s.Mobile).ToList(), Is.EqualTo(expected.OrderBy(s => s.Mobile).ToList()));
        Assert.That(run.Sent, Is.EqualTo(expected.Count));
        Assert.That(run.Failed, Is.EqualTo(1), "the teacher whose number cannot be completed");
    }

    [Test]
    public async Task A_window_classes_refuses_fails_the_run_with_a_clear_text_and_throws_nothing()
    {
        var reminder = await AddDueReminderAsync();
        await TestDatabase.ExecuteAsync(
            "insert into notifications.notifier_runs (reminder_id, started_at, status, triggered_by, dry_run, to_date, error_message) values "
            + $"({reminder}, '2024-01-01T00:00:00+00:00', 'completed', {Admin}, 0, '2024-01-01', 'Rewind marker: long ago')");
        var gateway = new StubGateway();

        using var scope = factory.Services.CreateScope();
        var tick = await WhatsAppReminders.TickAsync(Deps(gateway, scope), CancellationToken.None);

        var run = tick.Runs.Single();
        Assert.That(run.Status, Is.EqualTo("failed"));
        var error = await TestDatabase.ScalarAsync<string>($"select error_message::text from notifications.notifier_runs where id = {run.RunId}", TestDatabase.OwnerConnection);
        Assert.That(error, Does.Contain("at most a year"));
        Assert.That(gateway.Sent, Is.Empty);
    }
}
