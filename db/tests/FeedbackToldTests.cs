using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;
using Tsr.Platform.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Telling a member that their feedback is handled (issue 437, FEEDBACK-R34 to R43, Q7 and Q8): POST /admin/feedback/{id}/handle with <c>tellSender</c> and <c>note</c>, against a real database,
/// through the API as the limited role. Members are synthetic (tokens 929001 and up).
/// </summary>
public sealed class FeedbackToldTests
{
    private const int Admin = 929001;
    private const int Named = 929002;
    private const int Sender = 929004;
    private const int Other = 929005;
    private const string AdminName = "Quillon Reviewer";
    private const string Failed = "Something went wrong. Try again.";
    private const string Told = """{"tellSender":true}""";

    // JSON a sender of broadcasts can store, and jsonb refuses: a cast of the column would fail on this row.
    private const string OddCriteria = """{"type":"CLASS","value":["\u0000"]}""";

    private readonly CaptureProvider logs = new();
    private MembershipTestKit kit = null!;

    // Every line with its whole exception: a leaked text may sit in an exception's message.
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
        logs.Lines.Clear();
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.feedback, platform.admin_access_log, platform.outbox, platform.outbound_messages, notifications.user_notifications, notifications.notifications, notifications.user_devices restart identity cascade");
        var adminId = await MembershipTestKit.AddMemberAsync(Admin, AdminName, "1");
        var namedId = await MembershipTestKit.AddMemberAsync(Named, "Second Reviewer", "1");
        await MembershipTestKit.AddMemberAsync(Sender, "Zorvath Sender", "1");
        await MembershipTestKit.AddMemberAsync(Other, "Zorvath Other", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({adminId}, 1); "
            + $"insert into access.user_permissions (user_id, permission, reason) values ({namedId}, 'feedback:review:all', 'feedback told test'); "
            + $"insert into notifications.user_devices (token, device_id) values ({Sender}, 'dev-929004-a'), ({Sender}, 'dev-929004-b'), ({Other}, 'dev-929005-a')");
    }

    private static Task AddFeedbackAsync(int id, int? sender = Sender, string text = "I would like an Islamic calendar") =>
        TestDatabase.ExecuteAsync(
            "insert into platform.feedback (id, user_id, client_id, message, created_at) values "
            + $"({id}, {(sender is null ? "null" : $"(select id from identity.users where token = {sender})")}, 'told-{id}', {MembershipTestKit.Quote(text)}, now())");

    private Task<MembershipTestKit.Reply> HandleAsync(int id, string? json, int reviewer = Admin) =>
        kit.SendAsync(reviewer, HttpMethod.Post, $"/admin/feedback/{id}/handle", json);

    private Task<MembershipTestKit.Reply> UnhandleAsync(int id) => kit.SendAsync(Admin, HttpMethod.Post, $"/admin/feedback/{id}/unhandle");

    private static string Telling(string note) => new JsonObject { ["tellSender"] = true, ["note"] = note }.ToJsonString();

    private static void ExpectResult(MembershipTestKit.Reply reply, string result)
    {
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["tellResult"]?.GetValue<string>(), Is.EqualTo(result));
        Assert.That(reply.Json["item"]!["isHandled"]!.GetValue<bool>(), Is.True);
    }

    private async Task<JsonArray> InboxAsync(int member = Sender)
    {
        var reply = await kit.SendAsync(member, HttpMethod.Get, "/user/notifications");
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!["notifications"]!.AsArray();
    }

    private static Task<long> PushesAsync() => MembershipTestKit.CountAsync("platform.outbound_messages");

    private static async Task<JsonNode> PushAsync() =>
        JsonNode.Parse(await TestDatabase.ScalarAsync<string>("select payload::text from platform.outbound_messages order by id limit 1", TestDatabase.OwnerConnection))!;

    private static async Task ExpectNothingSentAsync()
    {
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.Zero, "messages");
        Assert.That(await MembershipTestKit.CountAsync("notifications.user_notifications"), Is.Zero, "inbox rows");
        Assert.That(await PushesAsync(), Is.Zero, "queued pushes");
    }

    private static async Task ExpectUnhandledAsync(int id) =>
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", $"id = {id} and handled_at is null and told_at is null and told_note is null"), Is.EqualTo(1), "unhandled and not told");

    // TC-FEEDBACK-R35-01, R36-01
    [Test]
    public async Task Telling_the_sender_puts_one_message_in_their_inbox_and_queues_one_push_for_each_device()
    {
        await AddFeedbackAsync(1);

        var reply = await HandleAsync(1, Telling("  The calendar is in the app from version 2.0.3.  "));

        ExpectResult(reply, "told");
        var inbox = await InboxAsync();
        Assert.That(inbox, Has.Count.EqualTo(1));
        const string Body = "Thank you for your feedback: \"I would like an Islamic calendar\". The calendar is in the app from version 2.0.3.";
        Assert.That(inbox[0]!["title"]!.GetValue<string>(), Is.EqualTo("Your feedback to TSR"));
        Assert.That(inbox[0]!["body"]!.GetValue<string>(), Is.EqualTo(Body));
        Assert.That(inbox[0]!["isRead"]!.GetValue<bool>(), Is.False);
        Assert.That(await InboxAsync(Other), Is.Empty);
        Assert.That(await PushesAsync(), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages", "channel = 'push' and status = 'queued' and recipient in ('dev-929004-a', 'dev-929004-b')"), Is.EqualTo(2));
        var push = await PushAsync();
        Assert.That(push["title"]!.GetValue<string>(), Is.EqualTo("Your feedback to TSR"));
        Assert.That(push["body"]!.GetValue<string>(), Is.EqualTo(Body));
        Assert.That(push["data"]!.AsObject().Select(p => p.Key + "=" + p.Value), Is.EquivalentTo(["type=feedback_handled", "action_link=/notifications"]));
    }

    // TC-FEEDBACK-R35-02
    [Test]
    public async Task A_sender_with_no_device_still_finds_the_message_in_their_inbox()
    {
        await TestDatabase.ExecuteAsync($"delete from notifications.user_devices where token = {Sender}");
        await AddFeedbackAsync(1);

        ExpectResult(await HandleAsync(1, Told), "told");

        var inbox = await InboxAsync();
        Assert.That(inbox, Has.Count.EqualTo(1));
        Assert.That(inbox[0]!["body"]!.GetValue<string>(), Is.EqualTo("Thank you for your feedback: \"I would like an Islamic calendar\". The TSR team has looked at it."));
        Assert.That(await PushesAsync(), Is.Zero);
    }

    // TC-FEEDBACK-R37-01
    [Test]
    public async Task The_inbox_holds_the_whole_feedback_and_note_with_no_link_and_the_push_only_the_start()
    {
        var text = "zorvath &amp; " + new string('x', 1985) + "\nend";
        var note = new string('n', 500);
        await AddFeedbackAsync(1, text: text);

        ExpectResult(await HandleAsync(1, Telling(note)), "told");

        var message = (await InboxAsync())[0]!;
        Assert.That(message["body"]!.GetValue<string>(), Is.EqualTo("Thank you for your feedback: \"" + text.Replace("&amp;", "&", StringComparison.Ordinal) + "\". " + note));
        Assert.That(message["actionLink"], Is.Null);
        Assert.That((await PushAsync())["body"]!.GetValue<string>(), Is.EqualTo("Thank you for your feedback: \"zorvath & " + new string('x', 70) + "…\". " + note));
    }

    // TC-FEEDBACK-R38-01
    [Test]
    public async Task Nothing_the_member_reads_or_the_queue_holds_names_the_reviewer()
    {
        await AddFeedbackAsync(1);
        ExpectResult(await HandleAsync(1, Told), "told");

        var inbox = (await InboxAsync()).ToJsonString();
        var queue = await TestDatabase.ScalarAsync<string>("select string_agg(o::text, ' ') from platform.outbound_messages o", TestDatabase.OwnerConnection);

        foreach (var read in new[] { inbox, queue })
        {
            Assert.That(read, Does.Not.Contain(AdminName).And.Not.Contain("929001"));
        }
    }

    // TC-FEEDBACK-Q9-01: the send history needs only notifications:broadcast, which can be granted by name.
    [Test]
    public async Task The_send_history_leaves_out_the_answers_to_feedback()
    {
        await AddFeedbackAsync(1, text: "vexillum text");
        ExpectResult(await HandleAsync(1, Told), "told");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_permissions (user_id, permission, reason) select id, 'notifications:broadcast:all', 'feedback told test' from identity.users where token = {Other}; "
            + "insert into notifications.notifications (title, body, target_audience_criteria, created_by) values ('Broadcast', 'b', '{\"type\":\"ALL_USERS\"}', 0), ('No type', 'b', '{}', 0), ('Odd', 'b', '" + OddCriteria + "', 0)");

        foreach (var reader in new[] { Other, Admin })
        {
            var history = await kit.SendAsync(reader, HttpMethod.Get, "/notifications/history");

            Assert.That(history.Status, Is.EqualTo(HttpStatusCode.OK), history.Body);
            Assert.That(string.Join("|", history.Json!["notifications"]!.AsArray().Select(n => n!["title"]!.GetValue<string>()).Order()), Is.EqualTo("Broadcast|No type|Odd"));
            Assert.That(history.Body, Does.Not.Contain("vexillum").And.Not.Contain("929004"));
        }
    }

    // TC-FEEDBACK-R39-01 and R39-02
    [Test]
    public async Task A_sender_is_told_once_whether_the_item_is_handled_twice_or_unhandled_and_handled_again()
    {
        await AddFeedbackAsync(1);

        ExpectResult(await HandleAsync(1, Telling("first note")), "told");
        var twice = await HandleAsync(1, Telling("second note"));
        ExpectResult(twice, "already_handled");
        var unhandled = await UnhandleAsync(1);
        Assert.That(unhandled.Json!["tellResult"], Is.Null);
        Assert.That(unhandled.Json["item"]!["isHandled"]!.GetValue<bool>(), Is.False);
        Assert.That(unhandled.Json["item"]!["toldAt"], Is.Not.Null, "still told while unhandled");
        var again = await HandleAsync(1, Telling("third note"));
        ExpectResult(again, "already_told");

        Assert.That(again.Json!["item"]!["toldNote"]!.GetValue<string>(), Is.EqualTo("first note"));
        Assert.That(await InboxAsync(), Has.Count.EqualTo(1));
        Assert.That(await PushesAsync(), Is.EqualTo(2));
    }

    // TC-FEEDBACK-R39-03
    [Test]
    public async Task A_sender_who_was_not_told_the_first_time_can_be_told_the_second()
    {
        await AddFeedbackAsync(1);

        ExpectResult(await HandleAsync(1, """{"tellSender":false,"note":"kept to ourselves"}"""), "not_asked");
        await ExpectNothingSentAsync();
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", "told_at is null and told_note is null"), Is.EqualTo(1), "a note that was not sent is not kept");
        await UnhandleAsync(1);
        ExpectResult(await HandleAsync(1, Told), "told");

        Assert.That(await InboxAsync(), Has.Count.EqualTo(1));
    }

    // TC-FEEDBACK-R39-04: both requests are made to wait on the row, so they really meet there.
    [Test]
    public async Task Two_reviewers_telling_at_once_send_one_message()
    {
        await AddFeedbackAsync(1);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, "select id from platform.feedback where id = 1 for update");

        var first = HandleAsync(1, Told);
        var second = HandleAsync(1, Told, Named);
        await WaitForWaitersAsync(2);
        await holder.CommitAsync();

        var replies = await Task.WhenAll(first, second);
        Assert.That(replies.Select(r => r.Json!["tellResult"]!.GetValue<string>()), Is.EquivalentTo(["told", "already_handled"]));
        Assert.That(await InboxAsync(), Has.Count.EqualTo(1));
        Assert.That(await PushesAsync(), Is.EqualTo(2));
    }

    // TC-FEEDBACK-R40-01
    [Test]
    public async Task An_item_whose_sender_has_no_account_is_handled_and_nothing_is_sent()
    {
        await AddFeedbackAsync(1, sender: null);
        await AddFeedbackAsync(2, sender: Other);
        await TestDatabase.ExecuteAsync(
            $"insert into identity.account_deletion_requests (id, token, status, source, requested_at, completed_at) values (929901, {Other}, 'completed', 'app', now(), now())");

        foreach (var id in new[] { 1, 2 })
        {
            var reply = await HandleAsync(id, Told);
            ExpectResult(reply, "no_account");
            Assert.That(reply.Json!["item"]!["senderHasAccount"]!.GetValue<bool>(), Is.False);
            Assert.That(reply.Json["item"]!["toldAt"], Is.Null);
        }

        await ExpectNothingSentAsync();
    }

    // TC-FEEDBACK-R40-03
    [Test]
    public async Task A_sender_with_an_account_and_a_blank_name_is_told()
    {
        await TestDatabase.ExecuteAsync($"update membership.member_profiles set name = '  ' where user_id = (select id from identity.users where token = {Sender})");
        await AddFeedbackAsync(1);

        var reply = await HandleAsync(1, Told);

        ExpectResult(reply, "told");
        Assert.That(reply.Json!["item"]!["senderHasAccount"]!.GetValue<bool>(), Is.True);
        Assert.That(await InboxAsync(), Has.Count.EqualTo(1));
    }

    // TC-FEEDBACK-R41-01 and the failure half of Q7-01
    [Test]
    public async Task A_message_that_cannot_be_recorded_leaves_the_item_unhandled_and_nothing_queued()
    {
        await AddFeedbackAsync(1, text: "vexillum secret text");
        await TestDatabase.ExecuteAsync(
            """
            create function notifications.fail_inbox() returns trigger language plpgsql as $$ begin raise exception 'inbox unavailable (test)'; end $$;
            create trigger fail_inbox before insert on notifications.user_notifications for each row execute function notifications.fail_inbox();
            """);
        try
        {
            var reply = await HandleAsync(1, Telling("vexillum secret note"));

            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
            Assert.That(reply.Detail, Is.EqualTo(Failed));
            await ExpectUnhandledAsync(1);
            await ExpectNothingSentAsync();
            Assert.That(logs.Lines.Any(l => l.StartsWith("feedback.update_failed", StringComparison.Ordinal)), Is.True);
            Assert.That(logs.Lines.Where(l => l.Contains("vexillum", StringComparison.Ordinal)), Is.Empty);
        }
        finally
        {
            await TestDatabase.ExecuteAsync("drop trigger fail_inbox on notifications.user_notifications; drop function notifications.fail_inbox();");
        }
    }

    // TC-FEEDBACK-R41-02
    [Test]
    public async Task Without_a_supplier_of_the_message_the_item_stays_unhandled()
    {
        await AddFeedbackAsync(1);
        using var unsupplied = new MembershipTestKit(services => services.AddScoped<IFeedbackNotice, NoFeedbackNotice>());

        var reply = await unsupplied.SendAsync(Admin, HttpMethod.Post, "/admin/feedback/1/handle", Told);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo(Failed));
        await ExpectUnhandledAsync(1);
        await ExpectNothingSentAsync();
    }

    // TC-FEEDBACK-R42-01
    [Test]
    public async Task The_list_shows_whether_the_sender_was_told_and_the_note()
    {
        await AddFeedbackAsync(1);
        await AddFeedbackAsync(2);
        await AddFeedbackAsync(3);
        await HandleAsync(1, Telling("shown note"));
        await HandleAsync(2, null);

        var items = (await kit.SendAsync(Named, HttpMethod.Get, "/admin/feedback")).Json!["items"]!.AsArray().ToDictionary(i => i!["id"]!.GetValue<int>(), i => i!);

        Assert.That(items[1]["toldAt"]!.GetValue<string>(), Does.Match(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d$"));
        Assert.That(items[1]["toldNote"]!.GetValue<string>(), Is.EqualTo("shown note"));
        foreach (var id in new[] { 2, 3 })
        {
            Assert.That(items[id]["toldAt"], Is.Null);
            Assert.That(items[id]["toldNote"], Is.Null);
            Assert.That(items[id]["senderHasAccount"]!.GetValue<bool>(), Is.True);
        }
    }

    private const string WithVersion = """{"tellSender":true,"releasedVersion":"2.0.4"}""";

    private async Task<JsonNode> MineAsync() =>
        (await kit.SendAsync(Sender, HttpMethod.Get, "/feedback")).Json!["items"]![0]!;

    private async Task<JsonNode> ListedAsync() =>
        (await kit.SendAsync(Named, HttpMethod.Get, "/admin/feedback")).Json!["items"]![0]!;

    // TC-FEEDBACK-R67-01
    [Test]
    public async Task The_version_is_answered_to_the_reviewer_and_to_the_member()
    {
        await AddFeedbackAsync(1);

        var reply = await HandleAsync(1, """{"tellSender":false,"releasedVersion":"  2.0.4  "}""");

        ExpectResult(reply, "not_asked");
        Assert.That(reply.Json!["item"]!["releasedVersion"]?.GetValue<string>(), Is.EqualTo("2.0.4"));
        Assert.That((await ListedAsync())["releasedVersion"]?.GetValue<string>(), Is.EqualTo("2.0.4"));
        Assert.That((await MineAsync())["releasedVersion"]?.GetValue<string>(), Is.EqualTo("2.0.4"));
        await ExpectNothingSentAsync();
    }

    // TC-FEEDBACK-R67-02: what an app that does not know the field sends, and a blank one.
    [TestCase(null)]
    [TestCase("""{"tellSender":true}""")]
    [TestCase("""{"tellSender":true,"releasedVersion":null}""")]
    [TestCase("""{"tellSender":true,"releasedVersion":"   "}""")]
    public async Task Without_a_version_the_item_has_none(string? json)
    {
        await AddFeedbackAsync(1);

        var reply = await HandleAsync(1, json);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["item"]!.AsObject().ContainsKey("releasedVersion"), Is.True);
        Assert.That(reply.Json["item"]!["releasedVersion"], Is.Null);
        Assert.That((await MineAsync())["releasedVersion"], Is.Null);
    }

    // TC-FEEDBACK-R68-01
    [TestCase("\"2.0\"")]
    [TestCase("\"v2.0.4\"")]
    [TestCase("\"2.0.4+10\"")]
    [TestCase("\"2.0.4.1\"")]
    [TestCase("\"12345.0.0\"")]
    [TestCase("\"2.0.\\u0664\"")]
    [TestCase("204")]
    public async Task A_value_that_is_not_a_version_is_refused_and_changes_nothing(string value)
    {
        await AddFeedbackAsync(1);

        var reply = await HandleAsync(1, $$"""{"tellSender":true,"releasedVersion":{{value}}}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo("releasedVersion must be a version like 2.0.4"));
        await ExpectUnhandledAsync(1);
        await ExpectNothingSentAsync();
    }

    // TC-FEEDBACK-R69-01
    [Test]
    public async Task The_one_message_names_the_version_before_the_note()
    {
        await AddFeedbackAsync(1);

        ExpectResult(await HandleAsync(1, """{"tellSender":true,"note":"It is in the app","releasedVersion":"2.0.4"}"""), "told");

        const string Body = "Thank you for your feedback: \"I would like an Islamic calendar\". Released in version 2.0.4. It is in the app";
        var inbox = await InboxAsync();
        Assert.That(inbox, Has.Count.EqualTo(1));
        Assert.That(inbox[0]!["body"]!.GetValue<string>(), Is.EqualTo(Body));
        Assert.That((await PushAsync())["body"]!.GetValue<string>(), Is.EqualTo(Body));
        Assert.That(await PushesAsync(), Is.EqualTo(2));
    }

    // TC-FEEDBACK-R70-01: a repeat changes nothing; unhandle clears the version, so the next mark can give another, with no second message.
    [Test]
    public async Task The_version_changes_only_by_unhandling_and_sends_nothing_again()
    {
        await AddFeedbackAsync(1);
        ExpectResult(await HandleAsync(1, WithVersion), "told");

        var repeat = await HandleAsync(1, """{"tellSender":true,"releasedVersion":"2.0.5"}""");
        ExpectResult(repeat, "already_handled");
        Assert.That(repeat.Json!["item"]!["releasedVersion"]?.GetValue<string>(), Is.EqualTo("2.0.4"));

        var unhandled = await UnhandleAsync(1);
        Assert.That(unhandled.Json!["item"]!["releasedVersion"], Is.Null);
        Assert.That((await MineAsync())["releasedVersion"], Is.Null);

        var again = await HandleAsync(1, """{"tellSender":true,"releasedVersion":"2.0.5"}""");
        ExpectResult(again, "already_told");
        Assert.That(again.Json!["item"]!["releasedVersion"]?.GetValue<string>(), Is.EqualTo("2.0.5"));
        Assert.That(await InboxAsync(), Has.Count.EqualTo(1));
        Assert.That(await PushesAsync(), Is.EqualTo(2));
    }

    // TC-FEEDBACK-R43-01
    [TestCase(null)]
    [TestCase("{}")]
    public async Task A_request_that_does_not_ask_marks_the_item_and_sends_nothing(string? json)
    {
        await AddFeedbackAsync(1);

        ExpectResult(await HandleAsync(1, json), "not_asked");

        await ExpectNothingSentAsync();
    }

    // TC-FEEDBACK-R34-03
    [Test]
    public async Task A_note_over_500_characters_or_a_malformed_body_is_refused_and_changes_nothing()
    {
        await AddFeedbackAsync(1);
        var refusals = new Dictionary<string, string>
        {
            [Telling(string.Concat(Enumerable.Repeat("\U0001F600", 501)))] = "note must be at most 500 characters",
            ["""{"tellSender":true,"note":5}"""] = "note must be text",
            ["""{"tellSender":true,"note":"a\u0000b"}"""] = "note must be text",
            ["""{"tellSender":"yes"}"""] = "tellSender must be true or false",
            ["{"] = "Invalid JSON body",
        };

        foreach (var (json, detail) in refusals)
        {
            var reply = await HandleAsync(1, json);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
            Assert.That(reply.Detail, Is.EqualTo(detail));
        }

        await ExpectUnhandledAsync(1);
        await ExpectNothingSentAsync();
        ExpectResult(await HandleAsync(1, Telling(string.Concat(Enumerable.Repeat("\U0001F600", 500)))), "told");
    }

    // TC-FEEDBACK-Q7-01
    [Test]
    public async Task No_log_line_and_no_event_carries_the_feedback_or_the_note()
    {
        await AddFeedbackAsync(1, text: "vexillum secret text");

        ExpectResult(await HandleAsync(1, Telling("vexillum secret note")), "told");

        Assert.That(logs.Lines, Is.Not.Empty);
        Assert.That(logs.Lines.Where(l => l.Contains("vexillum", StringComparison.Ordinal)), Is.Empty);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "payload::text like '%vexillum%'"), Is.Zero);
    }

    // TC-FEEDBACK-Q8-01
    [Test]
    public async Task Completing_a_deletion_leaves_no_copy_of_the_members_feedback_or_the_note()
    {
        await AddFeedbackAsync(1, text: "vexillum text");
        await AddFeedbackAsync(2, sender: Other, text: "another text");
        ExpectResult(await HandleAsync(1, Telling("vexillum note")), "told");
        ExpectResult(await HandleAsync(2, Telling("another note")), "told");
        await TestDatabase.ExecuteAsync("update platform.outbound_messages set status = 'sent' where recipient = 'dev-929004-a'");
        await TestDatabase.ExecuteAsync("insert into notifications.notifications (title, body, target_audience_criteria, created_by) values ('Odd', 'b', '" + OddCriteria + "', 0)");

        await CompleteDeletionAsync();

        await ExpectNoTraceAsync();
        Assert.That(await InboxAsync(Other), Has.Count.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages", "payload::text like '%another note%'"), Is.EqualTo(1));
    }

    // TC-FEEDBACK-Q8-02: the mark has written its message and holds the item; the deletion must wait for it and then see it.
    [Test]
    public async Task A_deletion_that_meets_a_mark_in_progress_erases_its_message_too()
    {
        await AddFeedbackAsync(1, text: "vexillum text");
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var mark = await connection.BeginTransactionAsync();
        await ExecuteAsync(
            connection,
            $$"""
            select id from platform.feedback where id = 1 for update;
            insert into platform.outbound_messages (channel, recipient, payload, dedupe_key, status) values ('push', 'dev-929004-a', '{"body":"vexillum"}', 'feedback-handled:1:abc', 'queued');
            with n as (insert into notifications.notifications (title, body, target_audience_criteria, created_by)
              values ('t', 'vexillum', '{"type":"FEEDBACK_HANDLED","feedback":1,"member":{{Sender}}}', 0) returning notification_id)
            insert into notifications.user_notifications (notification_id, user_token, is_read, created_at) select notification_id, {{Sender}}, 0, now() from n;
            """);

        var deletion = CompleteDeletionAsync();
        await WaitForWaitersAsync(1);
        await mark.CommitAsync();
        await deletion;

        await ExpectNoTraceAsync();
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages", "recipient = 'dev-929004-a'"), Is.Zero, "the device id");
    }

    private static async Task CompleteDeletionAsync()
    {
        var request = await TestDeletionKit.AddRequestAsync(Sender);
        using var deletions = new TestDeletionKit(new FakeFirebase());
        ReplyAssert.Expect(await deletions.CompleteAsync(Admin, request), HttpStatusCode.OK);
    }

    private static async Task ExpectNoTraceAsync()
    {
        foreach (var table in new[] { "platform.feedback", "platform.outbound_messages", "platform.outbox", "notifications.notifications" })
        {
            Assert.That(await MembershipTestKit.CountAsync(table + " x", "x::text like '%vexillum%'"), Is.Zero, table);
        }

        Assert.That(await MembershipTestKit.CountAsync("notifications.user_notifications", $"user_token = {Sender}"), Is.Zero);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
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
