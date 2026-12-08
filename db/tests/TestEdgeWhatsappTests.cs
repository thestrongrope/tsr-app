using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Tsr.Notifications.Api.Domain;

namespace Tsr.Db.Tests;

/// <summary>
/// The access rule of all ten /admin/whatsapp/* routes, and the four link routes (which still pass through to the gateway), against a FAKE gateway at the <see cref="INotifier"/> boundary (no gateway exists in any test stack).
/// What the fake received is the proof: a refused call reaches it with nothing. The six routes on this side's tables (reminders, runs, the test message) are proved in <c>TestWhatsAppRoutesTests</c>.
/// Members: 927001 super admin (whatsapp:manage), 927002 gents admin (role 3, no whatsapp:manage), 927003 plain member. Each rate-limit test uses its own token (the limit is in memory per host).
/// </summary>
public sealed class TestEdgeWhatsappTests
{
    private const int Super = 927001;
    private const int GentsAdmin = 927002;
    private const int Plain = 927003;
    private const string Denied = "You do not have permission to do that";

    private sealed class FakeNotifier : INotifier
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public NotifierAnswer Answer { get; set; } = new(200, "{}");

        private Task<NotifierAnswer> Record(string call)
        {
            Calls.Enqueue(call);
            return Task.FromResult(Answer);
        }

        public Task<NotifierAnswer> StatusAsync(CancellationToken ct) => Record("status");

        public Task<NotifierAnswer> QrAsync(CancellationToken ct) => Record("qr");

        public Task<NotifierAnswer> RelinkAsync(CancellationToken ct) => Record("relink");

        public Task<NotifierAnswer> LogoutAsync(CancellationToken ct) => Record("logout");

        public Task<NotifierAnswer> SendAsync(string mobile, string text, CancellationToken ct) => Record("send");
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

    private readonly FakeNotifier fake = new();
    private readonly CaptureLogs logs = new();
    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services =>
    {
        services.AddSingleton<INotifier>(fake);
        services.AddLogging(builder => builder.AddProvider(logs));
    });

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.admin_access_log restart identity");
        await TestDatabase.ExecuteAsync("truncate notifications.notifier_runs, notifications.notifier_reminders restart identity cascade");
        foreach (var token in new[] { Super, GentsAdmin, Plain, 927010, 927011, 927012, 927013, 927014, 927015 })
        {
            var id = await MembershipTestKit.AddMemberAsync(token, "Edge Member " + token, "1");
            var role = token == GentsAdmin ? 3 : (token == Plain ? 0 : 1);
            if (role != 0)
            {
                await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({id}, {role})");
            }
        }

        fake.Calls.Clear();
        fake.Answer = new NotifierAnswer(200, "{}");
    }

    private static readonly (string Method, string Path, string? Body)[] AllRoutes =
    [
        ("GET", "/admin/whatsapp/reminders", null),
        ("PUT", "/admin/whatsapp/reminders/5", """{"enabled":true}"""),
        ("POST", "/admin/whatsapp/reminders/5/run", "{}"),
        ("GET", "/admin/whatsapp/runs", null),
        ("GET", "/admin/whatsapp/runs/5", null),
        ("POST", "/admin/whatsapp/test", """{"mobile":"+910000000000","message":"hello"}"""),
        ("GET", "/admin/whatsapp/link", null),
        ("GET", "/admin/whatsapp/link/qr", null),
        ("POST", "/admin/whatsapp/link/relink", "{}"),
        ("POST", "/admin/whatsapp/link/logout", "{}"),
    ];

    private Task<MembershipTestKit.Reply> As(int token, string method, string path, string? body = null) =>
        kit.SendAsync(token, new HttpMethod(method), path, body);

    [Test]
    public async Task Every_route_refuses_a_member_without_whatsapp_manage_with_403_and_never_reaches_the_notifier()
    {
        foreach (var (method, path, body) in AllRoutes)
        {
            foreach (var caller in new[] { Plain, GentsAdmin })
            {
                var reply = await As(caller, method, path, body);
                Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{method} {path} as {caller}: {reply.Body}");
                Assert.That(reply.Detail, Is.EqualTo(Denied), $"{method} {path}");
            }
        }

        Assert.That(fake.Calls, Is.Empty);
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log"), Is.Zero);
    }

    [Test]
    public async Task Every_route_refuses_nobody_with_401_and_never_reaches_the_notifier()
    {
        foreach (var (method, path, body) in AllRoutes)
        {
            var reply = await kit.SendUnsignedAsync(new HttpMethod(method), path, body);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}: {reply.Body}");
        }

        Assert.That(fake.Calls, Is.Empty);
    }

    [Test]
    public async Task The_link_and_qr_answers_carry_no_store_on_200_401_403_and_503()
    {
        fake.Answer = new NotifierAnswer(200, """{"connected":true}""");
        var ok = await kit.SendRawAsync(Super, HttpMethod.Get, "/admin/whatsapp/link");
        fake.Answer = new NotifierAnswer(500, "{}");
        var unavailable = await kit.SendRawAsync(Super, HttpMethod.Get, "/admin/whatsapp/link/qr");
        var denied = await kit.SendRawAsync(Plain, HttpMethod.Get, "/admin/whatsapp/link/qr");
        var nobody = await kit.SendRawAsync(null, HttpMethod.Post, "/admin/whatsapp/link/relink");

        Assert.That(ok.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(unavailable.Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(denied.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(nobody.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        foreach (var reply in new[] { ok, unavailable, denied, nobody })
        {
            Assert.That(reply.CacheControl, Is.EqualTo("no-store"));
        }
    }

    [TestCase(0, 20, false)]
    [TestCase(1, 60, false)]
    [TestCase(1, 61, true)]
    [TestCase(1, -1, true)]
    public async Task A_qr_older_than_60_seconds_or_of_unknown_age_is_withheld_and_never_logged(int _, int age, bool stale)
    {
        fake.Answer = new NotifierAnswer(200, $$"""{"qr":"SECRET-QR-VALUE","generated_seconds_ago":{{age}}}""");

        var reply = await As(Super, "GET", "/admin/whatsapp/link/qr");
        fake.Answer = new NotifierAnswer(200, "{}");
        await As(Super, "POST", "/admin/whatsapp/link/relink", "{}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["stale"]!.GetValue<bool>(), Is.EqualTo(stale));
        Assert.That(reply.Json["qr"] is null, Is.EqualTo(stale));
        var captured = string.Join('\n', logs.Lines);
        Assert.That(captured, Does.Contain("whatsapp.relinked"), "positive control: the capture sees this host's log lines");
        Assert.That(captured, Does.Not.Contain("SECRET-QR-VALUE"));
    }

    [Test]
    public async Task A_qr_without_an_age_is_withheld_a_missing_qr_is_503_and_a_404_means_no_code_yet()
    {
        fake.Answer = new NotifierAnswer(200, """{"qr":"SECRET-QR-VALUE"}""");
        var ageless = await As(Super, "GET", "/admin/whatsapp/link/qr");
        fake.Answer = new NotifierAnswer(200, """{"qr":""}""");
        var empty = await As(Super, "GET", "/admin/whatsapp/link/qr");
        fake.Answer = new NotifierAnswer(404, "{}");
        var none = await As(Super, "GET", "/admin/whatsapp/link/qr");

        Assert.That(ageless.Json!["qr"], Is.Null);
        Assert.That(ageless.Json["stale"]!.GetValue<bool>(), Is.True);
        Assert.That(empty.Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(none.Json!["qr"], Is.Null);
        Assert.That(none.Json["stale"]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public async Task The_link_state_is_connected_waiting_or_offline_and_503_when_the_notifier_cannot_be_asked()
    {
        var states = new List<string>();
        foreach (var body in new[] { """{"connected":1}""", """{"connected":0,"awaiting_qr":1}""", """{"connected":"0","awaiting_qr":"0"}""", "[]" })
        {
            fake.Answer = new NotifierAnswer(200, body);
            states.Add((await As(Super, "GET", "/admin/whatsapp/link")).Json!["state"]!.GetValue<string>());
        }

        fake.Answer = new NotifierAnswer(200, "not json");
        var notJson = await As(Super, "GET", "/admin/whatsapp/link");
        fake.Answer = new NotifierAnswer(404, "{}");
        var notFound = await As(Super, "GET", "/admin/whatsapp/link");

        Assert.That(states, Is.EqualTo(new List<string> { "connected", "waiting", "offline", "offline" }));
        Assert.That(notJson.Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(notFound.Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    [Test]
    public async Task The_link_read_limit_is_90_a_minute_shared_by_link_and_qr()
    {
        fake.Answer = new NotifierAnswer(200, """{"connected":true}""");
        for (var i = 0; i < 45; i++)
        {
            Assert.That((await As(927010, "GET", "/admin/whatsapp/link")).Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await As(927010, "GET", "/admin/whatsapp/link/qr")).Status, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));
        }

        var over = await kit.SendRawAsync(927010, HttpMethod.Get, "/admin/whatsapp/link");
        var other = await As(927011, "GET", "/admin/whatsapp/link");

        Assert.That(over.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(over.CacheControl, Is.EqualTo("no-store"));
        Assert.That(over.Body, Does.Contain("Too many requests. Please wait a minute and try again."));
        Assert.That(other.Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task The_change_limit_is_6_a_minute_shared_by_relink_and_logout_and_a_limited_call_writes_no_audit_row()
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.That((await As(927012, "POST", "/admin/whatsapp/link/relink", "{}")).Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await As(927012, "POST", "/admin/whatsapp/link/logout", "{}")).Status, Is.EqualTo(HttpStatusCode.OK));
        }

        var rowsBefore = await MembershipTestKit.CountAsync("platform.admin_access_log", "token = 927012");
        var seventh = await kit.SendRawAsync(927012, HttpMethod.Post, "/admin/whatsapp/link/relink", "{}");
        var rowsAfter = await MembershipTestKit.CountAsync("platform.admin_access_log", "token = 927012");

        Assert.That(seventh.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(seventh.CacheControl, Is.EqualTo("no-store"));
        Assert.That(rowsBefore, Is.EqualTo(6));
        Assert.That(rowsAfter, Is.EqualTo(6));
        Assert.That(fake.Calls, Has.Count.EqualTo(6));
    }

    [Test]
    public async Task Ten_simultaneous_relinks_by_one_member_give_exactly_six_attempts_four_429s_and_six_audit_rows()
    {
        var replies = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => As(927015, "POST", "/admin/whatsapp/link/relink", "{}")));

        Assert.That(replies.Count(r => r.Status == HttpStatusCode.OK), Is.EqualTo(6));
        Assert.That(replies.Count(r => r.Status == HttpStatusCode.TooManyRequests), Is.EqualTo(4));
        Assert.That(fake.Calls, Has.Count.EqualTo(6));
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", "token = 927015"), Is.EqualTo(6));
    }

    [TestCase("/admin/whatsapp/link/relink", "Re-link failed. The link is unchanged; please try again.")]
    [TestCase("/admin/whatsapp/link/logout", "Logout failed. The link is unchanged; please try again.")]
    public async Task Relink_and_logout_write_one_audit_row_before_the_call_also_when_the_notifier_fails(string path, string failedText)
    {
        fake.Answer = new NotifierAnswer(500, """{"error":"boom"}""");

        var failed = await As(927013, "POST", path, "{}");
        fake.Answer = new NotifierAnswer(200, "{}");
        var done = await As(927014, "POST", path, "{}");

        Assert.That(failed.Status, Is.EqualTo(HttpStatusCode.BadGateway), failed.Body);
        Assert.That(failed.Detail, Is.EqualTo(failedText));
        Assert.That(done.Status, Is.EqualTo(HttpStatusCode.OK), done.Body);
        Assert.That(done.Json!["ok"]!.GetValue<bool>(), Is.True);
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", "token = 927013"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", "token = 927014"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", $"page = '{path}' and method = 'POST'"), Is.EqualTo(2));
    }

    [Test]
    public async Task The_notifier_writes_no_outbox_event_for_any_route()
    {
        var before = await MembershipTestKit.CountAsync("platform.outbox");
        foreach (var (method, path, body) in AllRoutes)
        {
            await As(Super, method, path, body);
        }

        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.EqualTo(before));
    }
}
