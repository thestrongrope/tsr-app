using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Tsr.Notifications.Api.Domain;

namespace Tsr.Db.Tests;

/// <summary>
/// The six /admin/whatsapp/* routes that read and write this side's tables (reminders, runs, the test message), against a real database as the limited role and a STUB GATEWAY at the <see cref="INotifier"/> boundary.
/// What the stub received and what the tables hold are the proof. Members: 928001 super admin (whatsapp:manage), 928002 plain member. Invented numbers only.
/// </summary>
public sealed class TestWhatsAppRoutesTests
{
    private const int Super = 928001;
    private const int Plain = 928002;
    private static readonly string[] RunDetailKeys = ["run", "messages"];
    private static readonly string[] TwoMobiles = ["910000000001", "910000000002"];
    private const string Gone = "reminder_id is required and must name a reminder";

    private sealed class Gateway : INotifier
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public ConcurrentQueue<(string Mobile, string Text)> Sent { get; } = new();

        public NotifierAnswer Status { get; set; } = new(200, """{"connected":true}""");

        public NotifierAnswer SendAnswer { get; set; } = new(200, """{"ok":true}""");

        public Task<NotifierAnswer> StatusAsync(CancellationToken ct)
        {
            Calls.Enqueue("status");
            return Task.FromResult(Status);
        }

        public Task<NotifierAnswer> SendAsync(string mobile, string text, CancellationToken ct)
        {
            Calls.Enqueue("send");
            Sent.Enqueue((mobile, text));
            return Task.FromResult(SendAnswer);
        }

        public Task<NotifierAnswer> QrAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<NotifierAnswer> RelinkAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<NotifierAnswer> LogoutAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class CaptureLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Capture(Lines);

        public void Dispose()
        {
        }

        private sealed class Capture(ConcurrentQueue<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Enqueue(formatter(state, exception) + exception);
        }
    }

    private readonly Gateway gateway = new();
    private readonly CaptureLogs logs = new();
    private MembershipTestKit kit = null!;
    private int reminder;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services =>
    {
        services.AddSingleton<INotifier>(gateway);
        services.AddLogging(builder => builder.AddProvider(logs));
    });

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate notifications.notifier_runs, notifications.notifier_reminders restart identity cascade");
        foreach (var token in new[] { Super, Plain })
        {
            var id = await MembershipTestKit.AddMemberAsync(token, "Wr Member " + token, "1");
            if (token == Super)
            {
                await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({id}, 1)");
            }
        }

        reminder = await AddReminderAsync("Wr Gents");
        gateway.Calls.Clear();
        gateway.Sent.Clear();
        gateway.Status = new NotifierAnswer(200, """{"connected":true}""");
        gateway.SendAnswer = new NotifierAnswer(200, """{"ok":true}""");
    }

    private static Task<int> AddReminderAsync(string name, int enabled = 1) =>
        TestDatabase.ScalarAsync<int>(
            "insert into notifications.notifier_reminders (name, gender, city, levels, lang, leeway_days, timezone, weekday, send_time, schedule_on, enabled, updated_at) values "
            + $"('{name}', 'gents', 'Testville', 'BILAL', 'english', 3, 'UTC', 4, '18:00', 1, {enabled}, '2026-11-01T10:00:00+00:00') returning id",
            TestDatabase.OwnerConnection);

    private static Task<long> AddRunAsync(int? reminderId, string status, string? error = null, string started = "2026-12-01T10:00:00+00:00", string? finished = null, string? from = null, string? to = null) =>
        TestDatabase.ScalarAsync<long>(
            "insert into notifications.notifier_runs (reminder_id, started_at, finished_at, from_date, to_date, status, error_message, sent_count, skipped_count, failed_count, dry_run) values "
            + $"({(reminderId is null ? "null" : reminderId.Value.ToString(CultureInfo.InvariantCulture))}, '{started}', {(finished is null ? "null" : "'" + finished + "'")}, {(from is null ? "null" : "'" + from + "'")}, {(to is null ? "null" : "'" + to + "'")}, "
            + $"'{status}', {(error is null ? "null" : "'" + error + "'")}, 4, 2, 1, 1) returning id",
            TestDatabase.OwnerConnection);

    private static Task<long> RunCountAsync() => TestDatabase.ScalarAsync<long>("select count(*) from notifications.notifier_runs", TestDatabase.OwnerConnection);

    private static Task<Dictionary<string, string?>?> ReminderRowAsync(int id) =>
        TestDatabase.RowAsync($"select gender::text, city::text, country::text, levels::text, lang::text, leeway_days, timezone::text, weekday, send_time::text, schedule_on, enabled, updated_by from notifications.notifier_reminders where id = {id}");

    private Task<MembershipTestKit.Reply> As(int token, string method, string path, string? body = null) => kit.SendAsync(token, new HttpMethod(method), path, body);

    private Task<MembershipTestKit.Reply> Run(string segment, string? body = "{}") => As(Super, "POST", "/admin/whatsapp/reminders/" + segment + "/run", body);

    // ---- permission before any work ----

    [TestCase("GET", "/admin/whatsapp/reminders", null)]
    [TestCase("PUT", "/admin/whatsapp/reminders/{r}", """{"enabled":0,"city":"Elsewhere"}""")]
    [TestCase("POST", "/admin/whatsapp/reminders/{r}/run", """{"dryRun":false}""")]
    [TestCase("GET", "/admin/whatsapp/runs", null)]
    [TestCase("GET", "/admin/whatsapp/runs/1", null)]
    [TestCase("POST", "/admin/whatsapp/test", """{"mobile":"+910000000001","message":"hello"}""")]
    public async Task A_refused_caller_changes_nothing_and_the_gateway_hears_nothing(string method, string path, string? body)
    {
        var url = path.Replace("{r}", reminder.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        var plain = await As(Plain, method, url, body);
        var nobody = await kit.SendUnsignedAsync(new HttpMethod(method), url, body);

        Assert.That(plain.Status, Is.EqualTo(HttpStatusCode.Forbidden), plain.Body);
        Assert.That(plain.Detail, Is.EqualTo("You do not have permission to do that"));
        Assert.That(nobody.Status, Is.EqualTo(HttpStatusCode.Unauthorized), nobody.Body);
        Assert.That(gateway.Calls, Is.Empty);
        Assert.That(await RunCountAsync(), Is.Zero);
        Assert.That((await ReminderRowAsync(reminder))!["city"], Is.EqualTo("Testville"));
        Assert.That((await ReminderRowAsync(reminder))!["updated_by"], Is.Null);
    }

    // ---- GET /reminders ----

    [Test]
    public async Task The_reminders_list_has_every_reminder_with_its_dates_in_utc_with_a_Z()
    {
        await AddReminderAsync("Wr Second", enabled: 0);

        var reply = await As(Super, "GET", "/admin/whatsapp/reminders");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var rows = reply.Json!["reminders"]!.AsArray();
        Assert.That(rows, Has.Count.EqualTo(2));
        var first = rows[0]!;
        Assert.That(first["id"]!.GetValue<int>(), Is.EqualTo(reminder));
        Assert.That(first["name"]!.GetValue<string>(), Is.EqualTo("Wr Gents"));
        Assert.That(first["type"]!.GetValue<string>(), Is.EqualTo("cform_missing"));
        Assert.That(first["city"]!.GetValue<string>(), Is.EqualTo("Testville"));
        Assert.That(first["country"], Is.Null);
        Assert.That(first["levels"]!.GetValue<string>(), Is.EqualTo("BILAL"));
        Assert.That(first["leewayDays"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(first["weekday"]!.GetValue<int>(), Is.EqualTo(4));
        Assert.That(first["sendTime"]!.GetValue<string>(), Is.EqualTo("18:00:00"));
        Assert.That(first["scheduleOn"]!.GetValue<bool>(), Is.True);
        Assert.That(first["enabled"]!.GetValue<bool>(), Is.True);
        Assert.That(first["updatedAt"]!.GetValue<string>(), Is.EqualTo("2026-11-01T10:00:00Z"));
        Assert.That(rows[1]!["enabled"]!.GetValue<bool>(), Is.False);
        Assert.That(gateway.Calls, Is.Empty);
    }

    // ---- PUT /reminders/{id} ----

    [Test]
    public async Task Updating_saves_only_the_present_keys_in_snake_case_and_records_the_actors_token()
    {
        var reply = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", """{"leewayDays":7,"country":"India","unknown":1,"sendTime":"9:30","enabled":"0"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var row = (await ReminderRowAsync(reminder))!;
        Assert.That((row["leeway_days"], row["country"], row["send_time"], row["enabled"]), Is.EqualTo(("7", "India", "09:30:00", "0")));
        Assert.That((row["city"], row["gender"], row["levels"], row["weekday"]), Is.EqualTo(("Testville", "gents", "BILAL", "4")), "what was not sent is left alone");
        Assert.That(row["updated_by"], Is.EqualTo(Super.ToString(CultureInfo.InvariantCulture)));
        var saved = reply.Json!["reminder"]!;
        Assert.That(saved["leewayDays"]!.GetValue<int>(), Is.EqualTo(7));
        Assert.That(saved["sendTime"]!.GetValue<string>(), Is.EqualTo("09:30:00"));
        Assert.That(saved["enabled"]!.GetValue<bool>(), Is.False);
        Assert.That(saved["updatedAt"]!.GetValue<string>(), Does.EndWith("Z").And.Not.EqualTo("2026-11-01T10:00:00Z"));
    }

    [Test]
    public async Task A_key_that_is_present_counts_even_when_null_so_a_city_can_be_cleared_when_a_country_is_set()
    {
        var reply = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", """{"city":null,"country":"India"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var row = (await ReminderRowAsync(reminder))!;
        Assert.That((row["city"], row["country"]), Is.EqualTo(((string?)null, (string?)"India")));
    }

    [TestCase("""{"gender":"men"}""", "gender must be one of gents, ladies")]
    [TestCase("""{"lang":"urdu"}""", "lang must be one of hinglish, english, gujarati, swahili")]
    [TestCase("""{"levels":"  "}""", "levels cannot be empty")]
    [TestCase("""{"leewayDays":61}""", "leeway_days must be a whole number from 0 to 60")]
    [TestCase("""{"timezone":"Mars/Base"}""", "timezone must be an IANA zone such as Asia/Kolkata or America/Chicago")]
    [TestCase("""{"enabled":2}""", "enabled must be 0 or 1")]
    [TestCase("""{"weekday":9}""", "weekday must be 1 (Monday) to 7 (Sunday), or empty")]
    [TestCase("""{"sendTime":"25:00"}""", "send_time must be a time such as 13:00")]
    [TestCase("""{"city":null}""", "a reminder needs a city or a country")]
    [TestCase("""{"weekday":null}""", "a reminder cannot be scheduled without a weekday and a send time")]
    [TestCase("""{"city":"Pune","gender":"men"}""", "gender must be one of gents, ladies")]
    public async Task A_value_the_rules_refuse_is_a_400_with_the_notifiers_words_and_nothing_is_saved(string body, string expected)
    {
        var reply = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", body);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.BadRequest), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo(expected));
        var row = (await ReminderRowAsync(reminder))!;
        Assert.That((row["city"], row["gender"], row["updated_by"]), Is.EqualTo(((string?)"Testville", (string?)"gents", (string?)null)));
    }

    [Test]
    public async Task Updating_with_a_nul_byte_or_over_long_text_is_422_never_500()
    {
        var nul = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", """{"city":"a\u0000b"}""");
        var longText = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", "{\"city\":\"" + new string('x', 501) + "\"}");
        var overColumn = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", "{\"city\":\"" + new string('x', 101) + "\"}");
        var notJson = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", "not json");

        Assert.That(nul.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), nul.Body);
        Assert.That(longText.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), longText.Body);
        Assert.That(overColumn.Status, Is.EqualTo(HttpStatusCode.BadRequest), "over its column but under the 500 cap: the rules' own text, not a database error");
        Assert.That(notJson.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), notJson.Body);
        Assert.That((await ReminderRowAsync(reminder))!["city"], Is.EqualTo("Testville"));
    }

    [Test]
    public async Task Updating_with_a_bad_or_unknown_id_is_400_or_404_and_changes_nothing()
    {
        foreach (var segment in new[] { "0", "abc", "-3" })
        {
            var reply = await As(Super, "PUT", "/admin/whatsapp/reminders/" + segment, """{"enabled":true}""");
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.BadRequest), segment + " " + reply.Body);
            Assert.That(reply.Detail, Is.EqualTo("missing or invalid id"));
        }

        foreach (var segment in new[] { (reminder + 1000).ToString(CultureInfo.InvariantCulture), "99999999999999999999999999999999999999999999999999999999999999999999999999999999", "2147483648" })
        {
            var reply = await As(Super, "PUT", "/admin/whatsapp/reminders/" + segment, """{"enabled":true}""");
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), segment + " " + reply.Body);
            Assert.That(reply.Detail, Is.EqualTo("reminder not found"));
        }

        Assert.That((await ReminderRowAsync(reminder))!["updated_by"], Is.Null);
    }

    [TestCase("{r}abc")]
    [TestCase("{r}%3Fx%3D1")]
    [TestCase("{r}%2F..%2F..%2Fsend")]
    public async Task A_reminder_id_is_only_ever_its_integer_prefix(string template)
    {
        var segment = template.Replace("{r}", reminder.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        var reply = await As(Super, "PUT", "/admin/whatsapp/reminders/" + segment, """{"lang":"hinglish"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That((await ReminderRowAsync(reminder))!["lang"], Is.EqualTo("hinglish"));
        Assert.That(gateway.Calls, Is.Empty);
    }

    [Test]
    public async Task An_edit_with_no_known_key_saves_nothing_so_updated_by_stays()
    {
        var reply = await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", """{"name":"Renamed","type":"x"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["reminder"]!["name"]!.GetValue<string>(), Is.EqualTo("Wr Gents"));
        Assert.That((await ReminderRowAsync(reminder))!["updated_by"], Is.Null);
        Assert.That(reply.Json["reminder"]!["updatedAt"]!.GetValue<string>(), Is.EqualTo("2026-11-01T10:00:00Z"));
    }

    // ---- POST /reminders/{id}/run ----

    [TestCase("""{}""", true)]
    [TestCase("""{"dryRun":null}""", true)]
    [TestCase("""{"dryRun":"false"}""", true)]
    [TestCase("""{"dryRun":0}""", true)]
    [TestCase("""{"dryRun":[false]}""", true)]
    [TestCase("""{"dryRun":{"a":false}}""", true)]
    [TestCase("""{"dryRun":"true"}""", true)]
    [TestCase("""{"dryRun":true}""", true)]
    [TestCase("""{"dryRun":false}""", false)]
    public async Task A_run_is_a_dry_run_unless_dryRun_is_the_json_literal_false(string body, bool dry)
    {
        var reply = await Run(reminder.ToString(CultureInfo.InvariantCulture), body);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Accepted), reply.Body);
        Assert.That(reply.Json!["dryRun"]!.GetValue<bool>(), Is.EqualTo(dry));
        var runId = reply.Json["runId"]!.GetValue<long>();
        var row = (await TestDatabase.RowAsync($"select status::text, dry_run, triggered_by, reminder_id from notifications.notifier_runs where id = {runId}"))!;
        Assert.That((row["status"], row["dry_run"], row["triggered_by"], row["reminder_id"]), Is.EqualTo(("queued", dry ? "1" : "0", Super.ToString(CultureInfo.InvariantCulture), reminder.ToString(CultureInfo.InvariantCulture))));
        Assert.That(gateway.Calls, Is.Empty, "the route sends nothing: the worker carries the run out");
    }

    [TestCase("not json")]
    [TestCase("""{"dryRun":false""")]
    public async Task A_run_with_invalid_json_is_422_and_writes_nothing(string body)
    {
        var reply = await Run(reminder.ToString(CultureInfo.InvariantCulture), body);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_missing_body_is_a_dry_run()
    {
        var reply = await Run(reminder.ToString(CultureInfo.InvariantCulture), null);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Accepted), reply.Body);
        Assert.That(reply.Json!["dryRun"]!.GetValue<bool>(), Is.True);
        Assert.That(await TestDatabase.ScalarAsync<short>("select dry_run from notifications.notifier_runs", TestDatabase.OwnerConnection), Is.EqualTo(1));
    }

    [TestCase("{r}abc")]
    [TestCase("{r}%3Fx%3Dy")]
    [TestCase("{r}%2F..%2Flink%2Flogout")]
    public async Task A_run_request_reads_only_the_integer_prefix_of_the_reminder_id(string template)
    {
        var reply = await Run(template.Replace("{r}", reminder.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Accepted), reply.Body);
        Assert.That(await TestDatabase.ScalarAsync<int>("select reminder_id from notifications.notifier_runs", TestDatabase.OwnerConnection), Is.EqualTo(reminder));
        Assert.That(gateway.Calls, Is.Empty);
    }

    [TestCase("0")]
    [TestCase("abc")]
    [TestCase("-5")]
    [TestCase("2147483648")]
    [TestCase("99999999999999999999999999999999999999999999999999999999999999999999999999999999")]
    public async Task A_run_for_an_id_that_names_no_reminder_is_400_and_writes_nothing(string segment)
    {
        var reply = await Run(segment);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.BadRequest), segment + " " + reply.Body);
        Assert.That(reply.Detail, Is.EqualTo(Gone));
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_switched_off_reminder_is_409_with_its_name_and_a_run_in_flight_is_409_whether_queued_or_running()
    {
        var off = await AddReminderAsync("Wr Off", enabled: 0);
        var refused = await Run(off.ToString(CultureInfo.InvariantCulture));
        var first = await Run(reminder.ToString(CultureInfo.InvariantCulture));
        var queued = await Run(reminder.ToString(CultureInfo.InvariantCulture));
        await TestDatabase.ExecuteAsync("update notifications.notifier_runs set status = 'running'");
        var running = await Run(reminder.ToString(CultureInfo.InvariantCulture));

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Conflict), refused.Body);
        Assert.That(refused.Detail, Is.EqualTo("reminder \"Wr Off\" is switched off"));
        Assert.That(first.Status, Is.EqualTo(HttpStatusCode.Accepted), first.Body);
        Assert.That(queued.Status, Is.EqualTo(HttpStatusCode.Conflict), queued.Body);
        Assert.That(queued.Detail, Is.EqualTo("a run is already in progress"));
        Assert.That(running.Status, Is.EqualTo(HttpStatusCode.Conflict), running.Body);
        Assert.That(await RunCountAsync(), Is.EqualTo(1));
    }

    [TestCase("..")]
    [TestCase("%2e%2e")]
    [TestCase("")]
    public async Task A_dot_segment_or_an_empty_id_reaches_no_run_and_is_never_a_500(string segment)
    {
        var runRoute = await As(Super, "GET", "/admin/whatsapp/runs/" + segment);
        var runNow = await Run(segment);
        var update = await As(Super, "PUT", "/admin/whatsapp/reminders/" + segment, """{"enabled":true}""");

        foreach (var reply in new[] { runRoute, runNow, update })
        {
            Assert.That((int)reply.Status, Is.LessThan(500), segment + " " + reply.Body);
        }

        Assert.That(await RunCountAsync(), Is.Zero);
        Assert.That((await ReminderRowAsync(reminder))!["updated_by"], Is.Null);
        Assert.That(gateway.Calls, Is.Empty);
    }

    // ---- GET /runs ----

    [Test]
    public async Task The_runs_list_is_newest_first_shows_queued_as_running_and_maps_dates_with_a_Z_and_null_for_none()
    {
        var done = await AddRunAsync(reminder, "completed", error: "never shown in the list", started: "2026-12-01T10:00:00+00:00", finished: "2026-12-01T10:05:30+00:00", from: "2026-11-20", to: "2026-11-29");
        var waiting = await AddRunAsync(reminder, "queued", started: "2026-12-02T08:00:00+00:00");

        var reply = await As(Super, "GET", "/admin/whatsapp/runs");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var runs = reply.Json!["runs"]!.AsArray();
        Assert.That(runs.Select(r => r!["id"]!.GetValue<long>()), Is.EqualTo(new[] { waiting, done }));
        var queued = runs[0]!;
        Assert.That(queued["status"]!.GetValue<string>(), Is.EqualTo("running"), "a queued run is shown as running: the app polls only while it is running");
        Assert.That(queued["startedAt"]!.GetValue<string>(), Is.EqualTo("2026-12-02T08:00:00Z"));
        Assert.That(queued["finishedAt"], Is.Null);
        Assert.That((queued["fromDate"], queued["toDate"]), Is.EqualTo(((JsonNode?)null, (JsonNode?)null)));
        var completed = runs[1]!;
        Assert.That(completed["status"]!.GetValue<string>(), Is.EqualTo("completed"));
        Assert.That(completed["finishedAt"]!.GetValue<string>(), Is.EqualTo("2026-12-01T10:05:30Z"));
        Assert.That((completed["fromDate"]!.GetValue<string>(), completed["toDate"]!.GetValue<string>()), Is.EqualTo(("2026-11-20", "2026-11-29")));
        Assert.That((completed["sent"]!.GetValue<int>(), completed["skipped"]!.GetValue<int>(), completed["failed"]!.GetValue<int>(), completed["dryRun"]!.GetValue<bool>()), Is.EqualTo((4, 2, 1, true)));
        Assert.That(completed["reminderId"]!.GetValue<int>(), Is.EqualTo(reminder));
        Assert.That(completed["error"], Is.Null, "the list has no error text, as before");
    }

    [Test]
    public async Task The_runs_list_hides_rewind_markers_filters_by_reminder_and_reads_limit_as_the_notifier_did()
    {
        var other = await AddReminderAsync("Wr Other");
        await AddRunAsync(reminder, "completed", error: "Rewind marker: test");
        var mine = await AddRunAsync(reminder, "completed");
        var theirs = await AddRunAsync(other, "completed");
        var newest = await AddRunAsync(reminder, "failed", error: "boom");

        async Task<long[]> Ids(string query) =>
            [.. (await As(Super, "GET", "/admin/whatsapp/runs" + query)).Json!["runs"]!.AsArray().Select(r => r!["id"]!.GetValue<long>())];

        Assert.That(await Ids(string.Empty), Is.EqualTo(new[] { newest, theirs, mine }), "the marker is not listed");
        Assert.That(await Ids($"?reminderId={reminder}"), Is.EqualTo(new[] { newest, mine }));
        Assert.That(await Ids("?reminderId=0"), Is.EqualTo(new[] { newest, theirs, mine }), "0 names no reminder: every reminder's runs");
        Assert.That(await Ids("?limit=1"), Is.EqualTo(new[] { newest }));
        Assert.That(await Ids("?limit=0"), Is.EqualTo(new[] { newest, theirs, mine }), "0 is the default of 10");
        Assert.That(await Ids("?limit=5&limit=2"), Is.EqualTo(new[] { newest, theirs }), "the last repeated key counts");
        Assert.That(await Ids("?limit=5%26x%3D1&reminderId=7%26y"), Is.EqualTo(new[] { newest, theirs, mine }), "anything but digits is ignored");
        Assert.That(await Ids("?limit=-1&reminderId=1.5"), Is.EqualTo(new[] { newest, theirs, mine }));
        Assert.That(await Ids("?limit=" + new string('9', 19)), Is.EqualTo(new[] { newest, theirs, mine }), "over 18 digits is ignored");
        Assert.That(await Ids("?reminderId=" + new string('9', 18)), Is.Empty, "a huge but valid id names nothing");
    }

    [Test]
    public async Task The_runs_list_never_holds_more_than_100_whatever_the_limit()
    {
        await TestDatabase.ExecuteAsync("insert into notifications.notifier_runs (reminder_id, status) select " + reminder + ", 'completed' from generate_series(1, 105)");

        var reply = await As(Super, "GET", "/admin/whatsapp/runs?limit=500");
        var defaultList = await As(Super, "GET", "/admin/whatsapp/runs");

        Assert.That(reply.Json!["runs"]!.AsArray(), Has.Count.EqualTo(100));
        Assert.That(defaultList.Json!["runs"]!.AsArray(), Has.Count.EqualTo(10));
    }

    // ---- GET /runs/{id} ----

    [Test]
    public async Task A_run_is_shown_with_its_error_and_its_messages_in_order_and_a_queued_run_as_running()
    {
        var run = await AddRunAsync(reminder, "failed", error: "The gateway answered 500.", finished: "2026-12-01T10:05:30+00:00");
        await TestDatabase.ExecuteAsync(
            "insert into notifications.notifier_sent_messages (run_id, teacher_mobile, teacher_name, total_missing, message_excerpt, status, error, sent_at) values "
            + $"({run}, '910000000001', 'Wr Teacher One', 3, 'Salaam one', 'sent', null, '2026-12-01T10:01:00+00:00'), "
            + $"({run}, '910000000002', null, null, null, 'failed', 'no usable number', '2026-12-01T10:02:00+00:00')");
        var waiting = await AddRunAsync(reminder, "queued");

        var reply = await As(Super, "GET", $"/admin/whatsapp/runs/{run}");
        var queued = await As(Super, "GET", $"/admin/whatsapp/runs/{waiting}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var shown = reply.Json!["run"]!;
        Assert.That((shown["status"]!.GetValue<string>(), shown["error"]!.GetValue<string>()), Is.EqualTo(("failed", "The gateway answered 500.")));
        var messages = reply.Json["messages"]!.AsArray();
        Assert.That(messages.Select(m => m!["mobile"]!.GetValue<string>()), Is.EqualTo(TwoMobiles));
        Assert.That(messages[0]!["name"]!.GetValue<string>(), Is.EqualTo("Wr Teacher One"));
        Assert.That(messages[0]!["missing"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(messages[0]!["excerpt"]!.GetValue<string>(), Is.EqualTo("Salaam one"));
        Assert.That(messages[0]!["sentAt"]!.GetValue<string>(), Is.EqualTo("2026-12-01T10:01:00Z"));
        Assert.That((messages[1]!["name"], messages[1]!["missing"], messages[1]!["excerpt"]), Is.EqualTo(((JsonNode?)null, (JsonNode?)null, (JsonNode?)null)));
        Assert.That(messages[1]!["error"]!.GetValue<string>(), Is.EqualTo("no usable number"));
        Assert.That(queued.Json!["run"]!["status"]!.GetValue<string>(), Is.EqualTo("running"));
        Assert.That(queued.Json["messages"]!.AsArray(), Is.Empty);
    }

    [TestCase("{r}abc", 200)]
    [TestCase("{r}%2F..%2F..%2Fsend", 200)]
    [TestCase("{r}%3Fx%3D1", 200)]
    [TestCase("0", 400)]
    [TestCase("abc", 400)]
    [TestCase("-5", 400)]
    [TestCase("9999999", 404)]
    [TestCase("99999999999999999999999999999999999999999999999999999999999999999999999999999999", 404)]
    public async Task A_run_id_is_only_ever_an_integer(string template, int expected)
    {
        var run = await AddRunAsync(reminder, "completed");

        var reply = await As(Super, "GET", "/admin/whatsapp/runs/" + template.Replace("{r}", run.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        Assert.That((int)reply.Status, Is.EqualTo(expected), template + " " + reply.Body);
        Assert.That(gateway.Calls, Is.Empty);
        if (expected == 404)
        {
            Assert.That(reply.Detail, Is.EqualTo("run not found"));
        }
        else if (expected == 400)
        {
            Assert.That(reply.Detail, Is.EqualTo("missing or invalid id"));
        }
    }

    // ---- POST /test ----

    [Test]
    public async Task A_test_message_goes_through_the_gateway_and_is_recorded_as_a_finished_test_run_with_its_message()
    {
        var reply = await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":" +91 90000-00001 ","message":" DISTINCT-MESSAGE-TEXT "}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["status"]!.GetValue<string>(), Is.EqualTo("sent"));
        var runId = reply.Json["runId"]!.GetValue<long>();
        Assert.That(gateway.Sent.Single(), Is.EqualTo(("919000000001", "DISTINCT-MESSAGE-TEXT")));
        var run = (await TestDatabase.RowAsync($"select status::text, sent_count, skipped_count, failed_count, triggered_by, dry_run, reminder_id, finished_at is not null as finished, error_message from notifications.notifier_runs where id = {runId}"))!;
        Assert.That((run["status"], run["sent_count"], run["skipped_count"], run["failed_count"], run["finished"]), Is.EqualTo(("test", "1", "0", "0", "true")));
        Assert.That((run["triggered_by"], run["dry_run"], run["reminder_id"], run["error_message"]), Is.EqualTo((Super.ToString(CultureInfo.InvariantCulture), "0", (string?)null, (string?)null)));
        var message = (await TestDatabase.RowAsync($"select teacher_mobile::text, status::text, message_excerpt::text, error, teacher_name from notifications.notifier_sent_messages where run_id = {runId}"))!;
        Assert.That((message["teacher_mobile"], message["status"], message["message_excerpt"], message["error"], message["teacher_name"]), Is.EqualTo(("919000000001", "sent", "DISTINCT-MESSAGE-TEXT", (string?)null, (string?)null)));
        var captured = string.Join('\n', logs.Lines);
        Assert.That(captured, Does.Contain("whatsapp.test_sent"), "positive control: this request's own log line is captured");
        Assert.That(captured, Does.Not.Contain("9000000001").And.Not.Contain("DISTINCT-MESSAGE-TEXT"));
    }

    [Test]
    public async Task A_test_run_is_never_left_running_so_the_worker_cannot_fail_it_and_it_does_not_block_a_run_request()
    {
        await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":"+910000000003","message":"m"}""");

        var states = await TestDatabase.ScalarAsync<long>("select count(*) from notifications.notifier_runs where status in ('queued', 'running')", TestDatabase.OwnerConnection);
        var run = await Run(reminder.ToString(CultureInfo.InvariantCulture));

        Assert.That(states, Is.Zero);
        Assert.That(run.Status, Is.EqualTo(HttpStatusCode.Accepted), run.Body);
    }

    [Test]
    public async Task A_test_message_the_gateway_fails_is_500_with_its_error_text_and_recorded_as_failed()
    {
        gateway.SendAnswer = new NotifierAnswer(500, """{"error":"connection closed"}""");

        var reply = await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":"+910000000004","message":"m"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo("connection closed"));
        var run = (await TestDatabase.RowAsync("select status::text, sent_count, failed_count, error_message::text as error from notifications.notifier_runs"))!;
        Assert.That((run["status"], run["sent_count"], run["failed_count"], run["error"]), Is.EqualTo(("test", "0", "1", "connection closed")));
        var message = (await TestDatabase.RowAsync("select status::text, error::text as error from notifications.notifier_sent_messages"))!;
        Assert.That((message["status"], message["error"]), Is.EqualTo(("failed", "connection closed")));
    }

    [Test]
    public async Task A_test_message_while_whatsapp_is_not_connected_is_409_and_sends_and_records_nothing()
    {
        gateway.Status = new NotifierAnswer(200, """{"connected":false}""");

        var reply = await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":"+910000000005","message":"m"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Conflict), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo("WhatsApp not connected"));
        Assert.That(gateway.Sent, Is.Empty);
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_test_message_while_the_gateway_cannot_be_reached_is_502_notifier_unreachable_and_records_nothing()
    {
        gateway.Status = NotifierAnswer.Unreachable;

        var reply = await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":"+910000000006","message":"m"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.BadGateway), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo("notifier unreachable"));
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task A_test_message_while_a_run_is_in_flight_is_409_before_anything_else()
    {
        await AddRunAsync(reminder, "queued");

        var reply = await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":"","message":""}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Conflict), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo("a run is already in progress"));
        Assert.That(gateway.Calls, Is.Empty);
    }

    [TestCase("""{"mobile":5,"message":["x"]}""", 400, "mobile and message are required")]
    [TestCase("""{"mobile":"+910000000007"}""", 400, "mobile and message are required")]
    [TestCase("""{"mobile":"   ","message":"m"}""", 400, "mobile and message are required")]
    [TestCase("""{"mobile":"abc","message":"m"}""", 400, "invalid mobile number")]
    [TestCase("""{"mobile":"+9\u00001","message":"m"}""", 422, null)]
    [TestCase("""{"mobile":"+910000000007","message":"a\u0000b"}""", 422, null)]
    public async Task A_test_message_without_usable_input_is_refused_and_sends_and_records_nothing(string body, int status, string? detail)
    {
        var reply = await As(Super, "POST", "/admin/whatsapp/test", body);

        Assert.That((int)reply.Status, Is.EqualTo(status), reply.Body);
        if (detail is not null)
        {
            Assert.That(reply.Detail, Is.EqualTo(detail));
        }

        Assert.That(gateway.Sent, Is.Empty);
        Assert.That(await RunCountAsync(), Is.Zero);
    }

    [Test]
    public async Task An_over_long_test_message_or_number_is_422()
    {
        var longMessage = await As(Super, "POST", "/admin/whatsapp/test", "{\"mobile\":\"+910000000008\",\"message\":\"" + new string('x', 4097) + "\"}");
        var longMobile = await As(Super, "POST", "/admin/whatsapp/test", "{\"mobile\":\"+" + new string('1', 40) + "\",\"message\":\"m\"}");

        Assert.That(longMessage.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), longMessage.Body);
        Assert.That(longMobile.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), longMobile.Body);
        Assert.That(gateway.Sent, Is.Empty);
    }

    [Test]
    public async Task A_long_test_message_keeps_its_first_500_characters_in_the_record()
    {
        var text = new string('x', 700);

        var reply = await As(Super, "POST", "/admin/whatsapp/test", "{\"mobile\":\"+910000000009\",\"message\":\"" + text + "\"}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(gateway.Sent.Single().Text, Has.Length.EqualTo(700));
        Assert.That(await TestDatabase.ScalarAsync<int>("select length(message_excerpt::text) from notifications.notifier_sent_messages", TestDatabase.OwnerConnection), Is.EqualTo(500));
    }

    [Test]
    public async Task These_routes_write_no_outbox_event()
    {
        var before = await MembershipTestKit.CountAsync("platform.outbox");
        await As(Super, "GET", "/admin/whatsapp/reminders");
        await As(Super, "PUT", $"/admin/whatsapp/reminders/{reminder}", """{"lang":"hinglish"}""");
        await Run(reminder.ToString(CultureInfo.InvariantCulture));
        await As(Super, "GET", "/admin/whatsapp/runs");
        await As(Super, "POST", "/admin/whatsapp/test", """{"mobile":"+910000000010","message":"m"}""");

        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.EqualTo(before));
    }

    [Test]
    public async Task The_shapes_have_no_field_the_old_answers_did_not_have()
    {
        var run = await AddRunAsync(reminder, "completed");
        var runs = await As(Super, "GET", "/admin/whatsapp/runs");
        var detail = await As(Super, "GET", $"/admin/whatsapp/runs/{run}");
        var list = await As(Super, "GET", "/admin/whatsapp/reminders");

        string[] runKeys = ["id", "reminderId", "fromDate", "toDate", "status", "sent", "skipped", "failed", "dryRun", "error", "startedAt", "finishedAt"];
        string[] reminderKeys = ["id", "name", "type", "gender", "city", "country", "levels", "lang", "leewayDays", "timezone", "weekday", "sendTime", "scheduleOn", "enabled", "updatedAt"];
        Assert.That(((JsonObject)runs.Json!["runs"]![0]!).Select(p => p.Key), Is.EquivalentTo(runKeys));
        Assert.That(((JsonObject)detail.Json!["run"]!).Select(p => p.Key), Is.EquivalentTo(runKeys));
        Assert.That(((JsonObject)list.Json!["reminders"]![0]!).Select(p => p.Key), Is.EquivalentTo(reminderKeys));
        Assert.That(((JsonObject)detail.Json!).Select(p => p.Key), Is.EquivalentTo(RunDetailKeys));
    }
}
