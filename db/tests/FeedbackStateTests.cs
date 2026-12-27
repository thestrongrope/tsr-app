using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The states of feedback and a member's own list (issue 459, FEEDBACK-R55 to R65): GET /feedback, POST /admin/feedback/{id}/start and /unstart, against a real database, through the API as the
/// limited role. Members are synthetic (tokens 930101 and up).
/// </summary>
public sealed class FeedbackStateTests
{
    private const int Admin = 930101;
    private const int Named = 930102;
    private const int Sender = 930103;
    private const int Other = 930104;
    private const string ClosedDetail = "This feedback is closed. Mark it unhandled first.";
    private const string Failed = "Something went wrong. Try again.";

    private readonly CaptureProvider logs = new();
    private MembershipTestKit kit = null!;
    private int adminId;

    private sealed class CaptureProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(Lines);

        public void Dispose()
        {
        }
    }

    private sealed class CaptureLogger(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(formatter(state, exception) + " " + exception);
    }

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services => services.AddSingleton<ILoggerProvider>(logs));

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.feedback, platform.admin_access_log, platform.outbox, platform.outbound_messages, notifications.user_notifications, notifications.notifications, notifications.user_devices restart identity cascade");
        adminId = await MembershipTestKit.AddMemberAsync(Admin, "Quillon Reviewer", "1");
        var namedId = await MembershipTestKit.AddMemberAsync(Named, "Second Reviewer", "1");
        await MembershipTestKit.AddMemberAsync(Sender, "Zorvath Sender", "1");
        await MembershipTestKit.AddMemberAsync(Other, "Zorvath Other", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({adminId}, 1); "
            + $"insert into access.user_permissions (user_id, permission, reason) values ({namedId}, 'feedback:review:all', 'feedback state test'); "
            + $"insert into notifications.user_devices (token, device_id) values ({Sender}, 'dev-930103')");
        logs.Lines.Clear();
    }

    private static Task AddAsync(int id, int sender = Sender, string created = "2026-01-05 10:00:00", string? handled = null, string? started = null, string? note = null, string text = "zorvath feedback")
    {
        static string At(string? time) => time is null ? "null" : $"timestamptz '{time}+00'";
        return TestDatabase.ExecuteAsync(
            "insert into platform.feedback (id, user_id, client_id, message, created_at, handled_at, started_at, told_at, told_note) values "
            + $"({id}, (select id from identity.users where token = {sender}), 'state-{id}', {MembershipTestKit.Quote(text)}, {At(created)}, {At(handled)}, {At(started)}, {(note is null ? "null" : At(handled))}, {MembershipTestKit.Quote(note)})");
    }

    private Task<MembershipTestKit.Reply> MarkAsync(int id, string mark, int reviewer = Admin, string? json = null) =>
        kit.SendAsync(reviewer, HttpMethod.Post, $"/admin/feedback/{id}/{mark}", json);

    private async Task ExpectStateAsync(int id, string mark, string state)
    {
        var reply = await MarkAsync(id, mark);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["item"]!["state"]!.GetValue<string>(), Is.EqualTo(state), mark);
        Assert.That(reply.Json["item"]!["isHandled"]!.GetValue<bool>(), Is.EqualTo(state == "closed"), mark);
    }

    private async Task<JsonNode> MineAsync(int member = Sender, string query = "")
    {
        var reply = await kit.SendAsync(member, HttpMethod.Get, "/feedback" + query);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private async Task<JsonNode> OnlyItemAsync() => (await MineAsync())["items"]!.AsArray().Single()!;

    private static int[] Ids(JsonNode page) => [.. page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<int>())];

    private int Logged(string start) => logs.Lines.Count(l => l.StartsWith(start, StringComparison.Ordinal));

    // TC-FEEDBACK-R55-02, R21-01 and R22-01
    [Test]
    public async Task The_review_list_gives_each_state_and_keeps_in_progress_among_the_unhandled()
    {
        await AddAsync(1, created: "2026-01-01 10:00:00");
        await AddAsync(2, created: "2026-01-02 10:00:00");
        await AddAsync(3, created: "2026-01-03 10:00:00");
        await AddAsync(4, created: "2026-01-04 10:00:00", handled: "2026-01-05 10:00:00");
        await ExpectStateAsync(2, "start", "in_progress");

        var reply = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback");

        Assert.That(Ids(reply.Json!), Is.EqualTo([3, 2, 1, 4]));
        Assert.That(reply.Json!["items"]!.AsArray().Select(i => i!["state"]!.GetValue<string>()), Is.EqualTo(["received", "in_progress", "received", "closed"]));
        Assert.That(reply.Json["counts"]!["unhandled"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(reply.Json["counts"]!["handled"]!.GetValue<int>(), Is.EqualTo(1));
    }

    // TC-FEEDBACK-R56-01, R56-02 and R32-01
    [Test]
    public async Task Starting_and_unstarting_change_the_state_once_log_no_text_and_send_nothing()
    {
        await AddAsync(1, text: "zorvath secret words");

        await ExpectStateAsync(1, "start", "in_progress");
        await ExpectStateAsync(1, "start", "in_progress");
        Assert.That(Logged($"feedback.started 1 {adminId}"), Is.EqualTo(1), "a repeat logs nothing");

        await ExpectStateAsync(1, "unstart", "received");
        await ExpectStateAsync(1, "unstart", "received");
        Assert.That(Logged($"feedback.unstarted 1 {adminId}"), Is.EqualTo(1));

        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", $"token = {Admin} and page = '/admin/feedback/1/start'"), Is.EqualTo(2));
        Assert.That(logs.Lines.Any(l => l.Contains("secret", StringComparison.Ordinal)), Is.False);
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages"), Is.Zero);
    }

    // TC-FEEDBACK-R56-03
    [Test]
    public async Task Without_the_review_permission_or_a_sign_in_nothing_changes()
    {
        await AddAsync(1);

        foreach (var mark in new[] { "start", "unstart" })
        {
            Assert.That((await MarkAsync(1, mark, Sender)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That((await kit.SendUnsignedAsync(HttpMethod.Post, $"/admin/feedback/1/{mark}")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", "started_at is not null"), Is.Zero);
    }

    [TestCase("0")]
    [TestCase("abc")]
    [TestCase("99999999")]
    public async Task An_item_that_does_not_exist_cannot_be_started(string id)
    {
        var reply = await kit.SendAsync(Admin, HttpMethod.Post, $"/admin/feedback/{id}/start");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(reply.Detail, Is.EqualTo("Feedback item not found"));
    }

    // TC-FEEDBACK-R57-01 and R57-02
    [Test]
    public async Task Unhandling_a_closed_item_returns_it_to_received_and_leaves_an_open_one_in_progress()
    {
        await AddAsync(1);
        await ExpectStateAsync(1, "start", "in_progress");
        await ExpectStateAsync(1, "unhandle", "in_progress");
        await ExpectStateAsync(1, "handle", "closed");
        await ExpectStateAsync(1, "unhandle", "received");
    }

    // TC-FEEDBACK-R65-01
    [Test]
    public async Task A_closed_item_can_be_neither_started_nor_unstarted()
    {
        await AddAsync(1, handled: "2026-01-06 10:00:00", started: "2026-01-05 12:00:00");
        await AddAsync(2, handled: "2026-01-06 10:00:00");

        foreach (var (id, mark) in new[] { (1, "unstart"), (2, "start") })
        {
            var reply = await MarkAsync(id, mark);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Conflict), reply.Body);
            Assert.That(reply.Detail, Is.EqualTo(ClosedDetail));
        }

        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", "id = 1 and started_at is not null and handled_at is not null"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", "id = 2 and started_at is null and handled_at is not null"), Is.EqualTo(1));
    }

    // TC-FEEDBACK-R65-02
    [TestCase("start", "handle", HttpStatusCode.OK, 1)]
    [TestCase("handle", "start", HttpStatusCode.Conflict, 0)]
    public async Task Closing_and_starting_at_once_leave_the_item_closed(string first, string second, HttpStatusCode start, int started)
    {
        await AddAsync(1);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("select id from platform.feedback where id = 1 for update", connection))
        {
            await command.ExecuteNonQueryAsync();
        }

        var one = MarkAsync(1, first);
        await WaitForWaitersAsync(1);
        var two = MarkAsync(1, second, Named);
        await WaitForWaitersAsync(2);
        await holder.CommitAsync();
        var replies = await Task.WhenAll(one, two);

        Assert.That(replies[first == "start" ? 0 : 1].Status, Is.EqualTo(start), "the start");
        Assert.That(replies[first == "start" ? 1 : 0].Status, Is.EqualTo(HttpStatusCode.OK), "the handle");
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", "started_at is not null"), Is.EqualTo(started), "a closed item is not written to");
        Assert.That((await OnlyItemAsync())["state"]!.GetValue<string>(), Is.EqualTo("closed"));
    }

    // TC-FEEDBACK-R30-01
    [Test]
    public async Task The_four_marks_share_120_calls_an_hour()
    {
        // Its own API, so its own limiter.
        using var own = new MembershipTestKit();
        await AddAsync(1);
        var marks = new[] { "start", "unstart", "handle", "unhandle" };
        for (var call = 0; call < 120; call++)
        {
            var allowed = await own.SendAsync(Admin, HttpMethod.Post, $"/admin/feedback/1/{marks[call % 4]}");
            Assert.That(allowed.Status, Is.EqualTo(HttpStatusCode.OK), "call " + call);
        }

        var refused = await own.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/1/start");

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That((await OnlyItemAsync())["state"]!.GetValue<string>(), Is.EqualTo("received"));
    }

    // TC-FEEDBACK-R59-01 and R61-02
    [Test]
    public async Task A_member_reads_all_their_feedback_newest_first_with_its_state_and_no_reviewer()
    {
        await AddAsync(1, created: "2026-01-01 10:00:00", handled: "2026-01-09 10:00:00", note: "It is in version 2.0.3.");
        await AddAsync(2, created: "2026-01-03 10:00:00", text: "zorvath &amp; more");
        await AddAsync(3, created: "2026-01-03 10:00:00", started: "2026-01-04 10:00:00");

        var page = await MineAsync();

        Assert.That(page.AsObject().Select(p => p.Key), Is.EqualTo(["items", "total", "page", "pageSize"]));
        Assert.That(Ids(page), Is.EqualTo([3, 2, 1]));
        var items = page["items"]!.AsArray();
        Assert.That(items.Select(i => i!["state"]!.GetValue<string>()), Is.EqualTo(["in_progress", "received", "closed"]));
        Assert.That(items[1]!["text"]!.GetValue<string>(), Is.EqualTo("zorvath & more"));
        Assert.That(items[1]!["createdAt"]!.GetValue<string>(), Is.EqualTo("2026-01-03T10:00:00"));
        Assert.That(items[2]!["note"]!.GetValue<string>(), Is.EqualTo("It is in version 2.0.3."));
        foreach (var item in items)
        {
            Assert.That(item!.AsObject().Select(p => p.Key), Is.EqualTo(["id", "text", "createdAt", "state", "note", "releasedVersion"]));
        }
    }

    // TC-FEEDBACK-R59-02
    [Test]
    public async Task The_list_comes_in_pages_of_50()
    {
        for (var id = 1; id <= 51; id++)
        {
            await AddAsync(id);
        }

        var first = await MineAsync();
        var second = await MineAsync(query: "?page=2");

        Assert.That(Ids(first), Has.Length.EqualTo(50));
        Assert.That(first["total"]!.GetValue<int>(), Is.EqualTo(51));
        Assert.That(Ids(second), Is.EqualTo([1]));
        Assert.That(second["page"]!.GetValue<int>(), Is.EqualTo(2));
    }

    // TC-FEEDBACK-R60-01
    [Test]
    public async Task The_note_shows_only_while_the_item_is_closed()
    {
        await AddAsync(1);

        await MarkAsync(1, "handle", json: """{"tellSender":true,"note":"First answer."}""");
        Assert.That((await OnlyItemAsync())["note"]!.GetValue<string>(), Is.EqualTo("First answer."));

        await MarkAsync(1, "unhandle");
        Assert.That((await OnlyItemAsync())["note"], Is.Null);

        await MarkAsync(1, "handle", json: """{"tellSender":true,"note":"Second answer."}""");
        Assert.That((await OnlyItemAsync())["note"]!.GetValue<string>(), Is.EqualTo("First answer."), "a member is told once");
    }

    // TC-FEEDBACK-R60-02
    [TestCase(null)]
    [TestCase("""{"tellSender":true}""")]
    public async Task An_item_closed_without_a_note_has_none(string? json)
    {
        await AddAsync(1);

        await MarkAsync(1, "handle", json: json);

        var item = await OnlyItemAsync();
        Assert.That(item["state"]!.GetValue<string>(), Is.EqualTo("closed"));
        Assert.That(item["note"], Is.Null);
    }

    // TC-FEEDBACK-R61-01
    [Test]
    public async Task A_member_never_reads_another_members_feedback_whatever_they_ask()
    {
        await AddAsync(1);
        await AddAsync(2, Other);
        var otherId = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {Other}", TestDatabase.OwnerConnection);

        Assert.That(Ids(await MineAsync()), Is.EqualTo([1]));
        Assert.That(Ids(await MineAsync(Other)), Is.EqualTo([2]));
        Assert.That(Ids(await MineAsync(query: $"?user_id={otherId}&userId={otherId}&token={Other}")), Is.EqualTo([1]));
        Assert.That((await MineAsync(Admin))["total"]!.GetValue<int>(), Is.Zero, "a reviewer's own list is their own too");
    }

    // TC-FEEDBACK-R61-03
    [Test]
    public async Task The_list_needs_a_sign_in_and_the_right_to_send_feedback()
    {
        await AddAsync(1);

        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, "/feedback")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Every member holds feedback:create, so the right is taken out of the catalog; its own API, because the catalog may be cached.
        await TestDatabase.ExecuteAsync("update access.permissions set name = 'feedback:create:off' where name = 'feedback:create:self'");
        try
        {
            using var own = new MembershipTestKit();
            Assert.That((await own.SendAsync(Sender, HttpMethod.Get, "/feedback")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("update access.permissions set name = 'feedback:create:self' where name = 'feedback:create:off'");
        }
    }

    // TC-FEEDBACK-R62-01, the API half
    [Test]
    public async Task A_list_or_a_start_that_fails_answers_500_and_is_logged()
    {
        await TestDatabase.ExecuteAsync("alter table platform.feedback rename to feedback_renamed");
        try
        {
            var list = await kit.SendAsync(Sender, HttpMethod.Get, "/feedback");
            var start = await MarkAsync(1, "start");

            Assert.That(list.Status, Is.EqualTo(HttpStatusCode.InternalServerError), list.Body);
            Assert.That(list.Detail, Is.EqualTo(Failed));
            Assert.That(start.Status, Is.EqualTo(HttpStatusCode.InternalServerError), start.Body);
            Assert.That(Logged("feedback.mine_failed"), Is.EqualTo(1));
            Assert.That(Logged("feedback.update_failed"), Is.EqualTo(1));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.feedback_renamed rename to feedback");
        }
    }

    private static async Task WaitForWaitersAsync(int count)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            if (await TestDatabase.ScalarAsync<long>("select count(*) from pg_stat_activity where wait_event_type = 'Lock'", TestDatabase.OwnerConnection) >= count)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"{count} requests never waited on the item");
    }
}
