using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.CompetitionWorld;

namespace Tsr.Db.Tests;

/// <summary>Trying out a quiz in testing with invited members (capabilities/quiz-competition.md, S1 to S11), against a real database.</summary>
[TestFixture]
public sealed class CompetitionInvitedTests
{
    private const string Mark = "TEST, prizes are not real: ";
    private const int Invited = 923010;
    private const int Outsider = 923011;

    private CompetitionWorld world = null!;

    [SetUp]
    public async Task StartAsync()
    {
        world = await CompetitionWorld.StartAsync();
        await CompetitionWorld.AddAsync(Invited);
        await CompetitionWorld.AddAsync(Outsider);
    }

    [TearDown]
    public async Task StopAsync()
    {
        world.Dispose();
        await ClearAsync();
    }

    private static string Text(JsonNode node, string name) => node[name]!.GetValue<string>();

    private static int Number(JsonNode node, string name) => node[name]!.GetValue<int>();

    private Task<JsonNode> Home(int? member) => world.Ok(HttpMethod.Get, "/quiz/info", caller: member);

    private Task<MembershipTestKit.Reply> SetInvited(int id, int token, bool invited, int? caller = Admin) =>
        world.Send(HttpMethod.Put, $"{Admins}/{id}/invited/{token}", new JsonObject { ["invited"] = invited }, caller);

    private async Task<JsonNode> InviteAsync(int id, int token, bool invited = true)
    {
        var reply = await SetInvited(id, token, invited);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private static (int Token, string Name)[] List(JsonNode run) =>
        [.. run["invited"]!.AsArray().Select(m => (Number(m!, "token"), Text(m!, "name")))];

    private async Task<(int Token, string Name)[]> SearchAsync(string term)
    {
        var answer = await world.Ok(HttpMethod.Get, $"{Admins}/members?q={Uri.EscapeDataString(term)}");
        return [.. answer["members"]!.AsArray().Select(m => (Number(m!, "token"), Text(m!, "name")))];
    }

    private static Task<long> Events() => MembershipTestKit.CountAsync("platform.outbox", "payload->>'action' = 'invited_changed'");

    /// <summary>Every member route of a quiz, each with the body it takes.</summary>
    private static (HttpMethod Method, string Path, JsonObject? Body)[] MemberRoutes(int id) =>
    [
        (HttpMethod.Get, $"/competitions/{id}", null),
        (HttpMethod.Get, Episode(id), null),
        (HttpMethod.Post, Episode(id) + "/entry", Answers([])),
        (HttpMethod.Get, $"/competitions/{id}/rules", null),
        (HttpMethod.Get, $"/competitions/{id}/winners", null),
    ];

    /// <summary>The caller is answered by every member route of the quiz exactly as for a quiz that does not exist.</summary>
    private async Task AssertUnknownAsync(int id, int? caller)
    {
        var unknown = MemberRoutes(999);
        foreach (var ((method, path, body), i) in MemberRoutes(id).Select((route, i) => (route, i)))
        {
            var hidden = await world.Send(method, path, body, caller);
            var none = await world.Send(method, unknown[i].Path, unknown[i].Body, caller);
            Assert.That((hidden.Status, hidden.Body), Is.EqualTo((none.Status, none.Body)), $"{method} {path} as {caller}");
        }
    }

    // ---------------------------------------------------------------- TC-QCOMP-S2-01

    [Test]
    public async Task An_invited_member_and_a_quiz_admin_see_the_quiz_in_testing_on_home_and_every_page()
    {
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);
        world.To(Start);

        foreach (var caller in (int[])[Invited, Admin])
        {
            var home = await Home(caller);
            Assert.That((Number(home, "competition_id"), Text(home, "status")), Is.EqualTo((id, "live")), $"Home of {caller}");
            foreach (var (method, path, _) in MemberRoutes(id).Where(r => r.Method == HttpMethod.Get))
            {
                await world.Ok(method, path, caller: caller);
            }
        }
    }

    // ---------------------------------------------------------------- TC-QCOMP-S3-01

    [Test]
    public async Task Anyone_not_invited_is_answered_as_for_a_quiz_that_does_not_exist()
    {
        const int InvitedElsewhere = 923012;
        await CompetitionWorld.AddAsync(InvitedElsewhere);
        var other = await world.CreateAsync(body => body["registration_at"] = null);
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);
        await InviteAsync(other, InvitedElsewhere);
        world.To(Start);

        foreach (var caller in (int?[])[Outsider, InvitedElsewhere, Member, null])
        {
            await AssertUnknownAsync(id, caller);
            var home = await Home(caller);
            Assert.That(Text(home, "status"), Is.EqualTo("offline"), $"Home of {caller}");
            Assert.That(home.ToJsonString(), Does.Not.Contain("Synthetic"), $"Home of {caller}");
        }
    }

    // ---------------------------------------------------------------- TC-QCOMP-S4-01

    [Test]
    public async Task Invited_members_take_part_in_a_mega_quiz_as_in_a_live_one_through_to_the_published_winners()
    {
        // 0 to 2 pass one episode each before its draw and win it. The student passes all three afterwards, so the overall prizes are theirs.
        int[] members = [923020, 923021, 923022];
        const int Student = 923025;
        const int Barred = 923023;
        const int Unfinished = 923024;
        foreach (var token in (int[])[.. members, Student])
        {
            await CompetitionWorld.AddAsync(token);
        }

        await CompetitionWorld.AddAsync(Barred, "Atlantis");
        await CompetitionWorld.AddAsync(Unfinished, country: "");
        var id = await world.CreateMegaAsync(change: body => (body["minimum_episodes"], body["excluded_countries"]) = (2, JsonNode.Parse("""["Atlantis"]""")));
        foreach (var token in (int[])[.. members, Student, Barred, Unfinished])
        {
            await InviteAsync(id, token);
        }

        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) "
            + $"values (9981, 'QM-1', 1, 'qmlnk1', 'Quiz Class', 3, {Admin}, 1, 'Offline', 'A', {Admin}) on conflict do nothing; "
            + $"insert into classes.class_students (class_id, token_no, joined_on, status) values (9981, {Student}, current_date, 'A')");
        for (var episode = 1; episode <= 3; episode++)
        {
            world.To(MegaStart(episode));
            var passed = await world.Score(id, members[episode - 1], 3, episode);
            Assert.That(passed["result"]!["passed"]!.GetValue<bool>(), Is.True);
            await world.Draw(id, "daily");
        }

        foreach (var episode in (int[])[1, 2, 3])
        {
            await world.Score(id, Student, 3, episode);
        }

        var excluded = await world.Enter(id, Barred, Answers([]));
        var unfinished = await world.Enter(id, Unfinished, Answers([]));
        Assert.That((excluded.Status, unfinished.Status), Is.EqualTo((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)));
        Assert.That(unfinished.Detail, Does.StartWith("Please complete your profile first."));

        world.To(MegaEnd);
        await world.Draw(id, "mega");
        var run = await world.Draw(id, "mega_student");
        Assert.That((Number(run["mega"]!, "token"), Number(run["mega_student"]!, "token")), Is.EqualTo((Student, Student)));
        await world.Ok(HttpMethod.Post, $"{Admins}/{id}/publish", new JsonObject { ["latest_winner"] = Number(await world.Run(id), "latest_winner") });

        var page = await world.Ok(HttpMethod.Get, $"/competitions/{id}/winners", caller: members[0]);
        Assert.That(page["episodes"]!.AsArray(), Has.Count.EqualTo(3));
        Assert.That((Text(page["mega_winner"]!, "name"), Text(page["student_winner"]!, "name")), Is.EqualTo(("Quiz " + Student, "Quiz " + Student)));
    }

    // ---------------------------------------------------------------- TC-QCOMP-S5-01

    [Test]
    public async Task A_quiz_in_testing_is_marked_on_home_and_every_page_and_a_live_one_is_not()
    {
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);
        world.To(Start);

        async Task<string[]> TitlesAsync(int caller) =>
        [
            Text(await Home(caller), "name"),
            Text(await world.Ok(HttpMethod.Get, $"/competitions/{id}", caller: caller), "title"),
            Text(await world.Look(id, caller), "title"),
            Text(await world.Ok(HttpMethod.Get, $"/competitions/{id}/winners", caller: caller), "title"),
            Text(await world.Ok(HttpMethod.Get, $"/competitions/{id}/rules", caller: caller), "title"),
        ];

        var marked = Mark + "Synthetic Grand Quiz";
        Assert.That(await TitlesAsync(Invited), Is.EqualTo((string[])[marked, marked, marked, marked, "Rules of " + marked]));
        Assert.That(await TitlesAsync(Admin), Is.EqualTo((string[])[marked, marked, marked, marked, "Rules of " + marked]));
        Assert.That(Text(await world.Read(id), "title"), Is.EqualTo("Synthetic Grand Quiz"), "the admin pages keep the stored title");

        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));

        const string Plain = "Synthetic Grand Quiz";
        Assert.That(await TitlesAsync(Invited), Is.EqualTo((string[])[Plain, Plain, Plain, Plain, "Rules of " + Plain]));
    }

    // ---------------------------------------------------------------- TC-QCOMP-S8-01

    [Test]
    public async Task An_invitation_shows_no_question_before_its_time_and_no_admin_page()
    {
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);
        world.To("2027-01-02T20:00:00+05:30");

        var episode = await world.Look(id, Invited);
        var overview = await world.Ok(HttpMethod.Get, $"/competitions/{id}", caller: Invited);
        Assert.That((Text(episode, "state"), episode["questions"]), Is.EqualTo(("upcoming", (JsonNode?)null)));
        Assert.That(episode.ToJsonString() + overview.ToJsonString(), Does.Not.Contain("correct_option").And.Not.Contain("One?"));
        var home = await Home(Invited);
        Assert.That((home["is_superuser"]!.GetValue<bool>(), home["admin_url"]), Is.EqualTo((false, (JsonNode?)null)));

        (HttpMethod, string, JsonObject?)[] admin =
        [
            (HttpMethod.Get, Admins, null),
            (HttpMethod.Get, $"{Admins}/{id}", null),
            (HttpMethod.Get, $"{Admins}/{id}/run", null),
            (HttpMethod.Get, $"{Admins}/{id}/episodes/1/questions", null),
            (HttpMethod.Put, $"{Admins}/{id}", new JsonObject()),
            (HttpMethod.Put, $"{Admins}/{id}/left-out/{Outsider}", new JsonObject { ["left_out"] = true }),
            (HttpMethod.Post, $"{Admins}/{id}/state", new JsonObject()),
            (HttpMethod.Post, $"{Admins}/{id}/draw", new JsonObject()),
            (HttpMethod.Post, $"{Admins}/{id}/entries", new JsonObject()),
            (HttpMethod.Post, $"{Admins}/{id}/publish", new JsonObject()),
            (HttpMethod.Post, $"{Admins}/{id}/copy", null),
            (HttpMethod.Post, $"{Admins}/{id}/test-entries/clear", null),
        ];
        foreach (var (method, path, body) in admin)
        {
            Assert.That((await world.Send(method, path, body, Invited)).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{method} {path}");
        }
    }

    // ---------------------------------------------------------------- TC-QCOMP-S9-01

    [Test]
    public async Task A_member_taken_off_sees_the_quiz_no_more_also_after_entering_it()
    {
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);
        world.To(Start);
        await world.Score(id, Invited, 3);

        await InviteAsync(id, Invited, false);

        await AssertUnknownAsync(id, Invited);
        Assert.That(Text(await Home(Invited), "status"), Is.EqualTo("offline"));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries"), Is.EqualTo(1), "the entry stays until the test entries are cleared");
    }

    // ---------------------------------------------------------------- TC-QCOMP-S10-01

    [Test]
    public async Task A_real_quiz_on_home_comes_before_the_test_one_which_keeps_its_address()
    {
        var test = await world.CreateAsync();
        await InviteAsync(test, Invited);
        await TestDatabase.ExecuteAsync(
            """
            insert into assessment.quiz_state (name, document, updated_at) values ('settings',
              '{"mode":"Live","quiz_type":"Grand","quiz_title":"Google quiz","quiz_registration":"2027-01-01 00:00:00","quiz_stop":"2027-01-09 00:00:00",
                "episodes":{"1":{"start":"2027-01-03 19:00:00","stop":"2027-01-03 20:00:00","form_id":"SYNTH"}}}', '2027-01-09')
            """);
        world.To(Start);

        Assert.That(Text(await Home(Invited), "name"), Is.EqualTo("Google quiz"));
        await world.Ok(HttpMethod.Get, $"/competitions/{test}", caller: Invited);

        var live = await world.CreateLiveAsync(body => body["title"] = "Real");

        Assert.That((Number(await Home(Invited), "competition_id"), Text(await Home(Invited), "name")), Is.EqualTo((live, "Real")));
        Assert.That(Text(await world.Ok(HttpMethod.Get, $"/competitions/{test}", caller: Invited), "title"), Is.EqualTo(Mark + "Synthetic Grand Quiz"));
    }

    // ---------------------------------------------------------------- TC-QCOMP-S1-01

    [Test]
    public async Task An_admin_invites_by_number_and_takes_off_again_and_repeating_changes_nothing()
    {
        const int Old = 923099;
        await TestDatabase.ExecuteAsync($"insert into identity.token_aliases (old_token, member_token, linked_by) values ({Old}, {Outsider}, {Admin})");
        var id = await world.CreateAsync();
        Assert.That(List(await world.Run(id)), Is.Empty);

        Assert.That(List(await InviteAsync(id, Invited)), Is.EqualTo(((int, string)[])[(Invited, "Quiz 923010")]));
        Assert.That(List(await InviteAsync(id, Old)), Is.EqualTo(((int, string)[])[(Invited, "Quiz 923010"), (Outsider, "Quiz 923011")]), "a linked number is the member's");
        await InviteAsync(id, Invited);
        Assert.That((await Events(), await MembershipTestKit.CountAsync("assessment.competition_invited")), Is.EqualTo((2L, 2L)));

        Assert.That(List(await InviteAsync(id, Invited, false)), Is.EqualTo(((int, string)[])[(Outsider, "Quiz 923011")]));
        await InviteAsync(id, Invited, false);
        Assert.That(await Events(), Is.EqualTo(3));
        var payload = await TestDatabase.RowAsync("select payload::text as p from platform.outbox where payload->>'action' = 'invited_changed' limit 1");
        Assert.That(payload!["p"], Does.Not.Contain("9230"), "no member number in the event");
    }

    // ---------------------------------------------------------------- TC-QCOMP-S1-02

    [Test]
    public async Task Members_are_found_by_part_of_a_name_or_by_number_without_their_email_or_mobile()
    {
        await MembershipTestKit.AddMemberAsync(923030, "zainab synthetic");
        await MembershipTestKit.AddMemberAsync(923031, "Ali Synthetic");
        await MembershipTestKit.AddMemberAsync(923032, "fifty 50% synthetic");
        var extra = await MembershipTestKit.AddMemberAsync(923033, "Noaccount Synthetic");
        await TestDatabase.ExecuteAsync($"update identity.users set firebase_uid = null where id = {extra}");
        await TestDatabase.ExecuteAsync("update membership.member_profiles set mobile = '5550000001'");

        Assert.That(await SearchAsync("SYNTHETIC"), Is.EqualTo(((int, string)[])[(923031, "Ali Synthetic"), (923032, "Fifty 50% Synthetic"), (923030, "Zainab Synthetic")]));
        Assert.That(await SearchAsync(" 923031 "), Is.EqualTo(((int, string)[])[(923031, "Ali Synthetic")]));
        Assert.That(await SearchAsync("z"), Is.Empty);
        Assert.That((await SearchAsync("0%")).Select(m => m.Token), Is.EqualTo((int[])[923032]));
        Assert.That(await SearchAsync("%%"), Is.Empty);
        Assert.That(await SearchAsync("5550000001"), Is.Empty, "a mobile number is not searched");
        Assert.That(await SearchAsync("example.invalid"), Is.Empty, "an email is not searched");
        var body = (await world.Send(HttpMethod.Get, $"{Admins}/members?q=synthetic")).Body;
        Assert.That(body, Does.Not.Contain("@").And.Not.Contain("5550000001"));
    }

    [Test]
    public async Task The_search_returns_at_most_20_and_stops_after_120_an_hour()
    {
        for (var token = 923040; token < 923065; token++)
        {
            await CompetitionWorld.AddAsync(token);
        }

        Assert.That(await SearchAsync("quiz"), Has.Length.EqualTo(20));
        for (var call = 2; call <= 120; call++)
        {
            await SearchAsync("q");
        }

        Assert.That((await world.Send(HttpMethod.Get, $"{Admins}/members?q=quiz")).Status, Is.EqualTo(HttpStatusCode.TooManyRequests));
    }

    // ---------------------------------------------------------------- TC-QCOMP-S1-03

    [Test]
    public async Task Only_a_quiz_admin_invites_or_searches()
    {
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);

        foreach (var caller in (int?[])[Invited, Outsider, null])
        {
            var expected = caller is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            Assert.That((await SetInvited(id, Outsider, true, caller)).Status, Is.EqualTo(expected), $"invite as {caller}");
            Assert.That((await SetInvited(999, Outsider, true, caller)).Status, Is.EqualTo(expected), $"refused before the quiz is read, as {caller}");
            Assert.That((await world.Send(HttpMethod.Get, $"{Admins}/members?q=quiz", caller: caller)).Status, Is.EqualTo(expected), $"search as {caller}");
        }

        Assert.That((await SetInvited(999, Outsider, true)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        var nobody = await SetInvited(id, 999999, true);
        Assert.That((nobody.Status, nobody.Detail), Is.EqualTo((HttpStatusCode.NotFound, "No member has this number.")));
        var empty = await world.Send(HttpMethod.Put, $"{Admins}/{id}/invited/{Outsider}", new JsonObject());
        Assert.That(empty.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), empty.Body);
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_invited"), Is.EqualTo(1));
    }

    // ---------------------------------------------------------------- TC-QCOMP-S6-01

    private static Task DeviceAsync(int token, string device) =>
        TestDatabase.ExecuteAsync($"insert into notifications.user_devices (token, device_id) values ({token}, '{device}')");

    private static async Task<(long Inbox, long Pushes)> Alerts(int token) =>
        (await MembershipTestKit.CountAsync("notifications.user_notifications", $"user_token = {token}"),
         await MembershipTestKit.CountAsync("platform.outbound_messages", $"recipient in (select device_id from notifications.user_devices where token = {token})"));

    [Test]
    public async Task Each_person_invited_gets_one_alert_that_opens_the_quiz_and_a_repeat_sends_none()
    {
        await DeviceAsync(Invited, "dev-923010-a");
        await DeviceAsync(Invited, "dev-923010-b");
        await DeviceAsync(Outsider, "dev-923011");
        var id = await world.CreateAsync();

        await InviteAsync(id, Invited);
        await InviteAsync(id, Outsider);
        await InviteAsync(id, Invited);

        Assert.That((await Alerts(Invited), await Alerts(Outsider)), Is.EqualTo(((1L, 2L), (1L, 1L))));
        var sent = await TestDatabase.RowAsync(
            "select title::text as t, body::text as b, action_link::text as l, target_audience_criteria::text as c from notifications.notifications limit 1");
        Assert.That((sent!["t"], sent["l"], sent["c"]), Is.EqualTo(("You are invited to try a quiz", $"/quiz/{id}", """{"type":"QUIZ_INVITE"}""")));
        Assert.That(sent["b"], Is.EqualTo($"It is a test, so its prizes are not real. Please do not share it. Open it at https://app.example.invalid/quiz/{id}"));
        var push = await TestDatabase.RowAsync("select payload::text as p from platform.outbound_messages limit 1");
        Assert.That(push!["p"], Does.Contain("quiz_announcement").And.Contain($"\"action_link\":\"/quiz/{id}\"").And.Not.Contain("Synthetic"));

        await InviteAsync(id, Invited, false);
        world.To("2026-12-31T12:00:00+05:30");
        await InviteAsync(id, Invited);

        Assert.That(await Alerts(Invited), Is.EqualTo((2L, 4L)));
    }

    // ---------------------------------------------------------------- TC-QCOMP-S7-01

    [Test]
    public async Task Nobody_else_hears_of_a_quiz_in_testing_not_even_who_may_see_the_alerts_sent()
    {
        const int Broadcaster = 923012;
        await CompetitionWorld.AddAsync(Broadcaster);
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_permissions (user_id, permission) select id, 'notifications:broadcast:all' from identity.users where token = {Broadcaster}");
        foreach (var token in (int[])[Invited, Outsider, Broadcaster, Member])
        {
            await DeviceAsync(token, "dev-" + token);
        }

        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);
        world.To(Start);
        await world.Score(id, Invited, 3);
        Assert.That((await world.SetEntries(id, open: false)).Status, Is.EqualTo(HttpStatusCode.OK));
        await world.Draw(id);
        await world.Ok(HttpMethod.Post, $"{Admins}/{id}/publish", new JsonObject { ["latest_winner"] = Number(await world.Run(id), "latest_winner") });

        Assert.That(await MembershipTestKit.CountAsync("notifications.user_notifications", $"user_token <> {Invited}"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbound_messages", $"recipient <> 'dev-{Invited}'"), Is.Zero);
        var history = await world.Ok(HttpMethod.Get, "/notifications/history", caller: Broadcaster);
        Assert.That(history["notifications"]!.AsArray(), Is.Empty);
    }

    // ---------------------------------------------------------------- TC-QCOMP-S11-01

    [Test]
    public async Task A_copy_and_a_live_quiz_have_nobody_invited()
    {
        var id = await world.CreateAsync();
        await InviteAsync(id, Invited);

        var copy = (await world.Ok(HttpMethod.Post, $"{Admins}/{id}/copy"))["id"]!.GetValue<int>();
        Assert.That(List(await world.Run(copy)), Is.Empty);
        Assert.That(List(await world.Run(id)), Has.Length.EqualTo(1));

        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        var refused = await SetInvited(id, Invited, true);
        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Only a quiz in testing can have invited members.")));
        Assert.That(List(await world.Run(id)), Is.Empty);
        Assert.That((await world.SetState(id, "testing")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(List(await world.Run(id)), Is.Empty);
    }
}
