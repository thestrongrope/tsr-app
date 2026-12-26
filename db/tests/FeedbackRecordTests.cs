using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Recording a WhatsApp request as a member's feedback (issue 460, FEEDBACK-R45 to R54, R64, Q10 to Q12): POST /admin/feedback and GET /admin/feedback/members, against a real database, through the
/// API as the limited role. Members are synthetic (tokens 930201 and up).
/// </summary>
public sealed class FeedbackRecordTests
{
    private const int Admin = 930201;
    private const int Named = 930202;
    private const int Asker = 930203;
    private const int Twin = 930204;
    private const int Plain = 930205;
    private const int Extra = 930206;
    private const int Unknown = 930299;
    private const string AdminName = "Quillon Reviewer";
    private const string Request = "I would like an Islamic calendar";
    private const string Failed = "Something went wrong. Try again.";
    private const string OtherDetails = "This request was already recorded with other details. Look for it in the list before you record it again.";

    private readonly CaptureProvider logs = new();
    private MembershipTestKit kit = null!;
    private int adminId;
    private int askerId;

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

    // Its own API for each test, so each has its own hourly limit.
    [SetUp]
    public async Task SeedAsync()
    {
        kit = new MembershipTestKit(services => services.AddSingleton<ILoggerProvider>(logs));
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.feedback, platform.admin_access_log, platform.outbox, platform.outbound_messages, notifications.user_notifications, notifications.notifications, notifications.user_devices restart identity cascade");
        adminId = await MembershipTestKit.AddMemberAsync(Admin, AdminName, "1");
        var namedId = await MembershipTestKit.AddMemberAsync(Named, "Second Reviewer", "1");
        askerId = await MembershipTestKit.AddMemberAsync(Asker, "Zorvath Asker", "2");
        await MembershipTestKit.AddMemberAsync(Twin, "Zorvath Asker", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Plain Member", "1");
        await MembershipTestKit.AddMemberAsync(Extra, "Zorvath Extra", "1");
        await TestDatabase.ExecuteAsync(
            $"update identity.users set firebase_uid = null, lastlogin = null where token = {Extra}; "
            + $"insert into access.user_roles (user_id, roleid) values ({adminId}, 1); "
            + $"insert into access.user_permissions (user_id, permission, reason) values ({namedId}, 'feedback:review:all', 'feedback record test'); "
            + $"insert into notifications.user_devices (token, device_id) values ({Asker}, 'dev-930203-a'), ({Asker}, 'dev-930203-b')");
        logs.Lines.Clear();
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    private static string Body(string clientId = "rec-1", int member = Asker, string text = Request, bool? operational = null)
    {
        var body = new JsonObject { ["clientId"] = clientId, ["memberToken"] = member, ["text"] = text };
        if (operational is bool mark)
        {
            body["operational"] = mark;
        }

        return body.ToJsonString();
    }

    private Task<MembershipTestKit.Reply> RecordAsync(string json, int reviewer = Admin) => kit.SendAsync(reviewer, HttpMethod.Post, "/admin/feedback", json);

    private async Task<JsonNode> RecordedAsync(string json, int reviewer = Admin)
    {
        var reply = await RecordAsync(json, reviewer);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        Assert.That(reply.Json!.AsObject().ContainsKey("tellResult") && reply.Json["tellResult"] is null, Is.True, "tellResult is null");
        return reply.Json["item"]!;
    }

    private static void ExpectRefusal(MembershipTestKit.Reply reply, HttpStatusCode status, string detail)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo(detail));
    }

    private Task<MembershipTestKit.Reply> SearchAsync(string q, int reviewer = Admin) =>
        kit.SendAsync(reviewer, HttpMethod.Get, "/admin/feedback/members?q=" + Uri.EscapeDataString(q));

    private async Task<string> FoundAsync(string q)
    {
        var reply = await SearchAsync(q);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return string.Join("|", reply.Json!["members"]!.AsArray().Select(m => m!["token"] + " " + m["name"]));
    }

    private async Task<JsonArray> InboxAsync(int member = Asker) =>
        (await kit.SendAsync(member, HttpMethod.Get, "/user/notifications")).Json!["notifications"]!.AsArray();

    private static async Task ExpectRowsAsync(int items, int messages, int pushes)
    {
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback"), Is.EqualTo(items), "items");
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'platform.feedback_submitted'"), Is.EqualTo(items), "events");
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.EqualTo(messages), "messages");
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages"), Is.EqualTo(pushes), "pushes");
    }

    private int Logged(string start) => logs.Lines.Count(l => l.StartsWith(start, StringComparison.Ordinal));

    // TC-FEEDBACK-R45-01, R12-01, R32-01
    [Test]
    public async Task A_recorded_request_is_the_members_feedback_with_the_reviewer_who_recorded_it()
    {
        var item = await RecordedAsync(Body(text: "  " + Request + "  "));

        Assert.That(item["text"]!.GetValue<string>(), Is.EqualTo(Request));
        Assert.That(item["state"]!.GetValue<string>(), Is.EqualTo("received"));
        Assert.That(item["sender"]!["token"]!.GetValue<int>(), Is.EqualTo(Asker));
        Assert.That(item["recordedBy"]!["name"]!.GetValue<string>(), Is.EqualTo(AdminName));
        Assert.That(item["recordedBy"]!["token"]!.GetValue<int>(), Is.EqualTo(Admin));
        Assert.That(item["isOperational"]!.GetValue<bool>(), Is.False);
        await ExpectRowsAsync(1, 1, 2);
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", $"user_id = {askerId} and recorded_by = {adminId} and message::text = '{Request}'"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", $"(payload::jsonb->>'userId')::int = {askerId}"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log", $"token = {Admin} and page = '/admin/feedback' and method = 'POST'"), Is.EqualTo(1));
        Assert.That(Logged($"feedback.recorded {item["id"]} {adminId}"), Is.EqualTo(1));
    }

    // TC-FEEDBACK-R46-01
    [Test]
    public async Task A_reviewer_finds_members_by_name_or_number_and_sees_name_and_number_only()
    {
        await TestDatabase.ExecuteAsync($"update membership.member_profiles set mobile = '5550930203' where user_id = {askerId}");

        Assert.That(await FoundAsync("zorVATH"), Is.EqualTo($"{Asker} Zorvath Asker|{Twin} Zorvath Asker"));
        Assert.That(await FoundAsync(" " + Twin + " "), Is.EqualTo($"{Twin} Zorvath Asker"));
        Assert.That(await FoundAsync("m930203@example"), Is.Empty, "never by email");
        Assert.That(await FoundAsync("5550930203"), Is.Empty, "never by mobile");
        var reply = await SearchAsync("zorvath", Named);
        Assert.That(reply.Json!.AsObject().Select(p => p.Key), Is.EqualTo(["members"]));
        Assert.That(reply.Json["members"]![0]!.AsObject().Select(p => p.Key), Is.EquivalentTo(["token", "name"]));
    }

    // TC-FEEDBACK-R46-02
    [Test]
    public async Task Nobody_without_an_account_is_found_and_a_short_or_wild_term_finds_nobody()
    {
        await MembershipTestKit.AddMemberAsync(7, "One Digit", "1");
        await DeletedAsync(Twin);

        Assert.That(await FoundAsync("zorvath"), Is.EqualTo($"{Asker} Zorvath Asker"));
        foreach (var term in new[] { "", " ", "z", "%", "%%", "__", $"{Extra}", $"{Twin}", "0", "99999999999999999999" })
        {
            Assert.That(await FoundAsync(term), Is.Empty, "term: " + term);
        }

        Assert.That(await FoundAsync("7"), Is.EqualTo("7 One Digit"));
        ExpectRefusal(await SearchAsync("a\0b"), HttpStatusCode.UnprocessableEntity, "q must be text");
    }

    [Test]
    public async Task At_most_20_members_are_answered_ordered_by_name_then_number()
    {
        for (var i = 0; i < 25; i++)
        {
            await MembershipTestKit.AddMemberAsync(931000 + i, "Quorra " + (char)('Z' - i), "1");
        }

        var found = (await FoundAsync("quorra")).Split('|');

        Assert.That(found, Has.Length.EqualTo(20));
        Assert.That(found[0], Is.EqualTo("931024 Quorra B"));
        Assert.That(found[19], Is.EqualTo("931005 Quorra U"));
    }

    // TC-FEEDBACK-R46-04: the lower user row is the one, also when only the higher one's name matches.
    [Test]
    public async Task Two_accounts_with_one_number_are_one_result_and_a_recording_goes_to_that_one()
    {
        await TestDatabase.ExecuteAsync(
            $"with u as (insert into identity.users (token, email, firebase_uid) values ({Asker}, 'second@example.invalid', 'uid-second') returning id) "
            + "insert into membership.member_profiles (user_id, name) select id, 'Quorra Second' from u");

        Assert.That(await FoundAsync($"{Asker}"), Is.EqualTo($"{Asker} Zorvath Asker"));
        Assert.That(await FoundAsync("quorra"), Is.Empty);
        await RecordedAsync(Body());
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback", $"user_id = {askerId}"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_member_with_a_blank_name_is_found_by_number_and_recorded_for()
    {
        await TestDatabase.ExecuteAsync($"update membership.member_profiles set name = ' ' where user_id = {askerId}");

        var found = (await SearchAsync($"{Asker}")).Json!["members"]!.AsArray();

        Assert.That(found.Single()!["name"]!.GetValue<string>().Trim(), Is.Empty);
        await RecordedAsync(Body());
    }

    // TC-FEEDBACK-R47-01
    [Test]
    public async Task Without_a_sign_in_or_the_review_permission_nothing_is_stored_sent_or_answered()
    {
        ExpectRefusal(await RecordAsync(Body(), Plain), HttpStatusCode.Forbidden, "You do not have permission to do that");
        ExpectRefusal(await SearchAsync("zorvath", Plain), HttpStatusCode.Forbidden, "You do not have permission to do that");
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Post, "/admin/feedback", Body())).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, "/admin/feedback/members?q=zorvath")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));

        await ExpectRowsAsync(0, 0, 0);
    }

    // TC-FEEDBACK-R48-01
    [Test]
    public async Task A_member_who_does_not_exist_or_has_no_account_is_refused_with_the_reason()
    {
        await DeletedAsync(Twin);

        ExpectRefusal(await RecordAsync(Body(member: Unknown)), HttpStatusCode.NotFound, "There is no member with this number.");
        ExpectRefusal(await RecordAsync(Body().Replace($"{Asker}", "3000000000", StringComparison.Ordinal)), HttpStatusCode.NotFound, "There is no member with this number.");
        ExpectRefusal(await RecordAsync(Body(member: Extra)), HttpStatusCode.Conflict, "This member has no account in the app.");
        ExpectRefusal(await RecordAsync(Body(member: Twin)), HttpStatusCode.Conflict, "This member has no account any more.");

        await ExpectRowsAsync(0, 0, 0);
    }

    // TC-FEEDBACK-R49-01
    [Test]
    public async Task A_malformed_field_is_refused_and_2000_characters_are_stored()
    {
        var refusals = new Dictionary<string, string>
        {
            ["{"] = "Invalid JSON body",
            [Body(clientId: "")] = "clientId is required",
            [Body(text: "  ")] = "text is required",
            [Body(text: string.Concat(Enumerable.Repeat("\U0001F600", 2001)))] = "text must be at most 2000 characters",
            [Body(text: "a\0b")] = "text must be text",
            [Body(member: 0)] = "memberToken must be a member number",
            ["""{"clientId":"a","text":"b"}"""] = "memberToken must be a member number",
            [Body().Replace("}", ",\"operational\":\"yes\"}", StringComparison.Ordinal)] = "operational must be true or false",
        };
        foreach (var (json, detail) in refusals)
        {
            ExpectRefusal(await RecordAsync(json), HttpStatusCode.UnprocessableEntity, detail);
        }

        await ExpectRowsAsync(0, 0, 0);
        await RecordedAsync(Body(text: string.Concat(Enumerable.Repeat("\U0001F600", 2000))));
    }

    // TC-FEEDBACK-R50-01
    [Test]
    public async Task The_same_recording_sent_again_keeps_one_item_and_one_message()
    {
        var first = await RecordedAsync(Body(operational: true));
        var again = await RecordedAsync(Body(operational: true));

        Assert.That(again.ToJsonString(), Is.EqualTo(first.ToJsonString()));
        await ExpectRowsAsync(1, 1, 2);
        Assert.That(Logged("feedback.recorded"), Is.EqualTo(1));
    }

    // TC-FEEDBACK-R50-01: both are made to wait on the member's lock, so they really meet there.
    [Test]
    public async Task The_same_recording_sent_twice_at_once_keeps_one_item_and_one_message()
    {
        await using var connection = await LockedAsync(askerId);

        var one = RecordedAsync(Body());
        var two = RecordedAsync(Body());
        await WaitForWaitersAsync(2);
        await ExecuteAsync(connection, "commit");
        var items = await Task.WhenAll(one, two);

        Assert.That(items[0]["id"]!.GetValue<int>(), Is.EqualTo(items[1]["id"]!.GetValue<int>()));
        await ExpectRowsAsync(1, 1, 2);
    }

    // TC-FEEDBACK-R50-02
    [Test]
    public async Task A_used_client_id_with_other_content_is_refused_and_changes_nothing()
    {
        await RecordedAsync(Body());
        await TestDatabase.ExecuteAsync($"insert into platform.feedback (user_id, client_id, message) values ({askerId}, 'own-1', '{Request}')");

        foreach (var json in new[] { Body(text: "Something else"), Body(text: Request.ToUpperInvariant()), Body(member: Twin), Body(operational: true), Body(clientId: "own-1") })
        {
            ExpectRefusal(await RecordAsync(json), HttpStatusCode.Conflict, OtherDetails);
        }

        Assert.That(await MembershipTestKit.CountAsync("platform.feedback"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.EqualTo(1));
    }

    // TC-FEEDBACK-R50-02: another recording has written its row and not committed; the unique index makes this one wait, then refuses it.
    [Test]
    public async Task A_client_id_being_used_for_another_member_is_refused_when_that_commits()
    {
        await using var connection = await LockedAsync();
        await ExecuteAsync(connection, $"insert into platform.feedback (user_id, recorded_by, client_id, message) values ({await UserIdAsync(Twin)}, {adminId}, 'rec-1', '{Request}')");

        var recording = RecordAsync(Body());
        await WaitForWaitersAsync(1);
        await ExecuteAsync(connection, "commit");

        ExpectRefusal(await recording, HttpStatusCode.Conflict, OtherDetails);
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.Zero);
    }

    // TC-FEEDBACK-R50-02: the two members have different locks, so neither waits for the other's.
    [Test]
    public async Task One_client_id_sent_at_once_for_two_members_stores_one()
    {
        await using var connection = await LockedAsync(askerId, await UserIdAsync(Twin));

        var one = RecordAsync(Body());
        var two = RecordAsync(Body(member: Twin));
        await WaitForWaitersAsync(2);
        await ExecuteAsync(connection, "commit");
        var replies = await Task.WhenAll(one, two);

        Assert.That(replies.Select(r => r.Status), Is.EquivalentTo([HttpStatusCode.Created, HttpStatusCode.Conflict]));
        Assert.That(replies.Single(r => r.Status == HttpStatusCode.Conflict).Detail, Is.EqualTo(OtherDetails));
        Assert.That(await MembershipTestKit.CountAsync("platform.feedback"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.EqualTo(1));
    }

    // TC-FEEDBACK-R50-03
    [Test]
    public async Task The_same_text_in_a_separate_recording_is_a_second_item()
    {
        await RecordedAsync(Body());
        await RecordedAsync(Body(clientId: "rec-2"));

        await ExpectRowsAsync(2, 2, 4);
    }

    // TC-FEEDBACK-R51-01
    [Test]
    public async Task The_member_gets_one_message_with_the_whole_text_and_a_push_with_its_start()
    {
        var text = "zorvath " + new string('x', 200);

        await RecordedAsync(Body(text: text));

        var message = (await InboxAsync()).Single()!;
        Assert.That(message["title"]!.GetValue<string>(), Is.EqualTo("Your request to TSR"));
        Assert.That(message["body"]!.GetValue<string>(), Is.EqualTo($"We have recorded your request from WhatsApp: \"{text}\". You can follow it in the app under My feedback."));
        Assert.That(message["actionLink"], Is.Null);
        Assert.That(await InboxAsync(Twin), Is.Empty);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages", "status = 'queued' and recipient in ('dev-930203-a', 'dev-930203-b')"), Is.EqualTo(2));
        var push = JsonNode.Parse(await TestDatabase.ScalarAsync<string>("select payload::text from platform.outbound_messages limit 1", TestDatabase.OwnerConnection))!;
        Assert.That(push["title"]!.GetValue<string>(), Is.EqualTo("Your request to TSR"));
        Assert.That(push["body"]!.GetValue<string>(), Is.EqualTo($"We have recorded your request from WhatsApp: \"{text[..80]}…\". You can follow it in the app under My feedback."));
        Assert.That(push["data"]!.AsObject().Select(p => p.Key + "=" + p.Value), Is.EquivalentTo(["type=feedback_recorded", "action_link=/notifications"]));
        foreach (var read in new[] { message.ToJsonString(), push.ToJsonString() })
        {
            Assert.That(read, Does.Not.Contain(AdminName).And.Not.Contain($"{Admin}"));
        }
    }

    // TC-FEEDBACK-R64-01
    [Test]
    public async Task The_member_still_hears_when_the_request_is_handled()
    {
        var item = await RecordedAsync(Body());
        Assert.That(item["toldAt"], Is.Null);

        var handled = await kit.SendAsync(Admin, HttpMethod.Post, $"/admin/feedback/{item["id"]}/handle", """{"tellSender":true,"note":"It is in the app."}""");

        Assert.That(handled.Json!["tellResult"]!.GetValue<string>(), Is.EqualTo("told"), handled.Body);
        Assert.That(handled.Json["item"]!["recordedBy"]!["token"]!.GetValue<int>(), Is.EqualTo(Admin));
        await ExpectRowsAsync(1, 2, 4);
    }

    // TC-FEEDBACK-R52-01 and the failure half of Q10-01
    [Test]
    public async Task A_message_that_cannot_be_recorded_stores_nothing()
    {
        await TestDatabase.ExecuteAsync(
            """
            create function notifications.fail_inbox() returns trigger language plpgsql as $$ begin raise exception 'inbox unavailable (test)'; end $$;
            create trigger fail_inbox before insert on notifications.user_notifications for each row execute function notifications.fail_inbox();
            """);
        try
        {
            ExpectRefusal(await RecordAsync(Body(text: "vexillum secret text")), HttpStatusCode.InternalServerError, Failed);

            await ExpectRowsAsync(0, 0, 0);
            Assert.That(Logged("feedback.record_failed"), Is.EqualTo(1));
            ExpectNoTextLogged();
        }
        finally
        {
            await TestDatabase.ExecuteAsync("drop trigger fail_inbox on notifications.user_notifications; drop function notifications.fail_inbox();");
        }
    }

    // TC-FEEDBACK-Q10-01
    [Test]
    public async Task No_log_line_and_no_event_carries_the_text()
    {
        await RecordedAsync(Body(text: "vexillum secret text"));
        await RecordAsync(Body(text: "vexillum other text"));
        await SearchAsync("vexillum");

        ExpectNoTextLogged();
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "payload::text like '%vexillum%'"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.admin_access_log l", "l::text like '%vexillum%'"), Is.Zero);
    }

    private void ExpectNoTextLogged()
    {
        Assert.That(logs.Lines, Is.Not.Empty);
        Assert.That(logs.Lines.Where(l => l.Contains("vexillum", StringComparison.Ordinal)), Is.Empty);
    }

    // TC-FEEDBACK-R53-01 and R54-01
    [Test]
    public async Task The_list_says_which_items_came_from_WhatsApp_who_recorded_them_and_the_operational_mark()
    {
        await TestDatabase.ExecuteAsync($"insert into platform.feedback (id, user_id, client_id, message) values (900, {askerId}, 'own-1', 'sent in the app')");
        await RecordedAsync(Body(operational: true), Named);
        await RecordedAsync(Body(clientId: "rec-2"));

        var items = await ListAsync();

        Assert.That(items[900]["recordedBy"], Is.Null);
        Assert.That(items[900]["isOperational"]!.GetValue<bool>(), Is.False);
        Assert.That(items[1]["recordedBy"]!["name"]!.GetValue<string>(), Is.EqualTo("Second Reviewer"));
        Assert.That(items[1]["isOperational"]!.GetValue<bool>(), Is.True);
        Assert.That(items[2]["isOperational"]!.GetValue<bool>(), Is.False);

        await DeletedAsync(Named);
        var recorder = (await ListAsync())[1]["recordedBy"]!;
        Assert.That(recorder["name"]!.GetValue<string>(), Is.EqualTo("Former member"));
        Assert.That(recorder["token"], Is.Null);
    }

    private async Task<Dictionary<int, JsonNode>> ListAsync() =>
        (await kit.SendAsync(Admin, HttpMethod.Get, "/admin/feedback")).Json!["items"]!.AsArray().ToDictionary(i => i!["id"]!.GetValue<int>(), i => i!);

    // TC-FEEDBACK-Q11-01
    [Test]
    public async Task Completing_a_deletion_leaves_no_copy_of_a_recorded_request()
    {
        await RecordedAsync(Body(text: "vexillum text"));

        await CompleteDeletionAsync();

        await ExpectNoTraceAsync();
    }

    // TC-FEEDBACK-Q11-02: the deletion has the member's lock; the recording waits for it and then sees that the account is gone.
    [Test]
    public async Task A_recording_that_meets_a_deletion_in_progress_waits_and_is_refused()
    {
        await using var connection = await LockedAsync(askerId);
        await ExecuteAsync(connection, $"insert into identity.account_deletion_requests (id, token, status, source, requested_at, completed_at) values (930901, {Asker}, 'completed', 'app', now(), now())");

        var recording = RecordAsync(Body());
        await WaitForWaitersAsync(1);
        await ExecuteAsync(connection, "commit");

        ExpectRefusal(await recording, HttpStatusCode.Conflict, "This member has no account any more.");
        await ExpectRowsAsync(0, 0, 0);
    }

    // TC-FEEDBACK-Q11-02, the other way round: a recording has written its item and its inbox message and waits to queue the push; the deletion waits for it and erases all three.
    [Test]
    public async Task A_deletion_that_meets_a_recording_in_progress_erases_it()
    {
        await using var connection = await LockedAsync();
        await ExecuteAsync(connection, "lock table platform.outbound_messages in share mode");

        var recording = RecordAsync(Body(text: "vexillum text"));
        await WaitForWaitersAsync(1);
        var deletion = CompleteDeletionAsync();
        await WaitForWaitersAsync(2);
        await ExecuteAsync(connection, "commit");
        await deletion;

        Assert.That((await recording).Status, Is.EqualTo(HttpStatusCode.Created));

        await ExpectNoTraceAsync();
    }

    // TC-FEEDBACK-Q12-01
    [Test]
    public async Task The_send_history_leaves_out_the_message()
    {
        await RecordedAsync(Body());

        var history = await kit.SendAsync(Admin, HttpMethod.Get, "/notifications/history");

        Assert.That(history.Status, Is.EqualTo(HttpStatusCode.OK), history.Body);
        Assert.That(history.Json!["notifications"]!.AsArray(), Is.Empty);
    }

    // TC-FEEDBACK-R30-01
    [Test]
    public async Task Marks_and_recordings_share_120_calls_an_hour_and_the_search_has_its_own()
    {
        var item = await RecordedAsync(Body());
        for (var call = 1; call < 120; call++)
        {
            var mark = await kit.SendAsync(Admin, HttpMethod.Post, $"/admin/feedback/{item["id"]}/{(call % 2 == 0 ? "unstart" : "start")}");
            Assert.That(mark.Status, Is.EqualTo(HttpStatusCode.OK), "call " + call);
        }

        Assert.That((await RecordAsync(Body(clientId: "rec-2"))).Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
        await ExpectRowsAsync(1, 1, 2);

        for (var call = 0; call < 120; call++)
        {
            Assert.That((await SearchAsync("zz")).Status, Is.EqualTo(HttpStatusCode.OK), "search " + call);
        }

        Assert.That((await SearchAsync("zz")).Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
    }

    // TC-FEEDBACK-R59-01
    [Test]
    public async Task The_member_finds_the_request_in_their_own_feedback()
    {
        await RecordedAsync(Body());

        var mine = (await kit.SendAsync(Asker, HttpMethod.Get, "/feedback")).Json!["items"]!.AsArray().Single()!;

        Assert.That(mine["text"]!.GetValue<string>(), Is.EqualTo(Request));
        Assert.That(mine["state"]!.GetValue<string>(), Is.EqualTo("received"));
        Assert.That(mine.AsObject().ContainsKey("recordedBy"), Is.False, "names no reviewer");
    }

    private static Task<int> UserIdAsync(int token) =>
        TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {token}", TestDatabase.OwnerConnection);

    private static Task DeletedAsync(int token) => TestDatabase.ExecuteAsync(
        $"insert into identity.account_deletion_requests (id, token, status, source, requested_at, completed_at) values ({token}, {token}, 'completed', 'app', now(), now())");

    private static async Task CompleteDeletionAsync()
    {
        var request = await TestDeletionKit.AddRequestAsync(Asker);
        using var deletions = new TestDeletionKit(new FakeFirebase());
        ReplyAssert.Expect(await deletions.CompleteAsync(Admin, request), HttpStatusCode.OK);
    }

    private static async Task ExpectNoTraceAsync()
    {
        foreach (var table in new[] { "platform.feedback", "platform.outbound_messages", "platform.outbox", "notifications.notifications" })
        {
            Assert.That(await MembershipTestKit.CountAsync(table + " x", "x::text like '%vexillum%'"), Is.Zero, table);
        }

        Assert.That(await MembershipTestKit.CountAsync("notifications.user_notifications", $"user_token = {Asker}"), Is.Zero);
    }

    // An open transaction that holds the feedback lock of these users (class 7400003); closing the connection or "commit" ends it.
    private static async Task<NpgsqlConnection> LockedAsync(params int[] userIds)
    {
        var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await ExecuteAsync(connection, "begin");
        foreach (var id in userIds)
        {
            await ExecuteAsync(connection, $"select pg_advisory_xact_lock(7400003, {id})");
        }

        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task WaitForWaitersAsync(int count)
    {
        for (var attempt = 0; attempt < 80; attempt++)
        {
            if (await TestDatabase.ScalarAsync<long>("select count(*) from pg_stat_activity where wait_event_type = 'Lock'", TestDatabase.OwnerConnection) >= count)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"{count} requests never waited on a lock");
    }
}
