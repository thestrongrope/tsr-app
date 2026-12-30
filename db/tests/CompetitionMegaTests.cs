using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Tsr.Assessment.Api.Workers;
using static Tsr.Db.Tests.CompetitionWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// A whole Mega quiz of our own, and closing the entries of either kind (capabilities/quiz-competition.md). Episodes start on 2, 3 and 4 January 2027 at 9:00 PM India time, the winner announcement is on 6 January.
/// </summary>
[TestFixture]
public sealed class CompetitionMegaTests
{
    private CompetitionWorld world = null!;

    [SetUp]
    public async Task StartAsync() => world = await CompetitionWorld.StartAsync();

    [TearDown]
    public async Task StopAsync()
    {
        world.Dispose();
        await ClearAsync();
    }

    private static async Task<int[]> MembersAsync(int count)
    {
        int[] tokens = [.. Enumerable.Range(923010, count)];
        foreach (var token in tokens)
        {
            await CompetitionWorld.AddAsync(token);
        }

        return tokens;
    }

    private static string Text(JsonNode node, string name) => node[name]!.GetValue<string>();

    private static int Number(JsonNode node, string name) => node[name]!.GetValue<int>();

    private static string[] States(JsonNode overview) => [.. overview["episodes"]!.AsArray().Select(e => Text(e!, "state"))];

    private Task<JsonNode> Overview(int id, int member) => world.Ok(HttpMethod.Get, $"/competitions/{id}", caller: member);

    private Task<JsonNode> Home(int? member) => world.Ok(HttpMethod.Get, "/quiz/info", caller: member);

    private static int[] Tokens(JsonNode run, string overall) => run[overall] is { } winner ? [Number(winner, "token")] : [];

    // ---------------------------------------------------------------- preparing, TC-M3, TC-M4

    [Test]
    public async Task A_mega_quiz_holds_one_list_of_daily_winners_and_goes_live_with_only_the_first_episodes_questions()
    {
        var id = await world.CreateMegaAsync(ready: 1, change: body => body["prizes"] = new JsonArray());
        Assert.That((await world.SetState(id, "live")).Detail, Is.EqualTo("This quiz cannot be made live yet. Set the number of daily winners."));
        var two = await world.Put(id, body => body["prizes"] = JsonNode.Parse("""[{"winners":1},{"winners":2}]"""));
        Assert.That((two.Status, two.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "A Mega quiz has one list of daily winners.")));
        await world.Save(id, body => body["prizes"] = JsonNode.Parse("""[{"label":"Anything","winners":2}]"""));
        Assert.That(Text((await world.Read(id))["prizes"]![0]!, "label"), Is.EqualTo("Daily"));

        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));

        var announced = await TestDatabase.RowAsync("select body::text as b from notifications.notifications");
        Assert.That(announced!["b"], Is.EqualTo("Mega Quiz: registration opens 1 January 2027 at 9:00 AM, starts 2 January 2027 at 9:00 PM."));
    }

    [Test]
    public async Task An_episode_without_questions_stays_closed_and_opens_once_they_are_added()
    {
        var id = await world.CreateLiveMegaAsync(ready: 1);
        world.To(MegaStart(2));

        var view = await world.Look(id, Member, 2);
        Assert.That(Text(view, "kind"), Is.EqualTo("mega"));
        Assert.That((Text(view, "state"), view["questions"]), Is.EqualTo(("not_ready", (JsonNode?)null)));
        var refused = await world.Enter(id, Member, Answers([]), 2);
        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "The questions of this episode are not ready yet.")));
        Assert.That(States(await Overview(id, Member)), Is.EqualTo((string[])["open", "not_ready", "upcoming"]));
        Assert.That((await world.Run(id))["warnings"]!.AsArray().Select(w => w!.GetValue<string>()), Is.EqualTo((string[])
        [
            "Episode 2 has no questions. It started on 3 January 2027 at 9:00 PM (India time).",
            "Episode 3 has no questions. It starts on 4 January 2027 at 9:00 PM (India time).",
        ]));
        var row = (await world.Ok(HttpMethod.Get, Admins))["items"]![0]!;
        Assert.That(Text(row, "warning"), Does.StartWith("Episode 2 has no questions.").And.Contain("Episode 3 has no questions."));

        await world.AddQuestions(id, 2);

        Assert.That(Text(await world.Look(id, Member, 2), "state"), Is.EqualTo("open"));
        await world.Score(id, Member, 3, 2);
    }

    private async Task RemindAsync()
    {
        using var worker = new QuizReminderWorker(world.Service<IServiceScopeFactory>(), NullLogger<QuizReminderWorker>.Instance);
        await worker.RunTickAsync(CancellationToken.None);
    }

    private static Task<long> Warnings() => MembershipTestKit.CountAsync("notifications.user_notifications n join notifications.notifications m using (notification_id)", "m.body like '%has no questions%'");

    [Test]
    public async Task The_admins_are_told_once_the_day_before_an_episode_without_questions()
    {
        var testing = await world.CreateMegaAsync(ready: 0);
        var id = await world.CreateLiveMegaAsync(ready: 1);
        await TestDatabase.ExecuteAsync("delete from notifications.user_notifications; delete from notifications.notifications");

        world.To("2027-01-02T20:00:00+05:30");
        await RemindAsync();
        Assert.That(await Warnings(), Is.Zero, "episode 2 starts more than a day later, and episode 1 has its questions");

        world.To("2027-01-02T22:00:00+05:30");
        await RemindAsync();
        await RemindAsync();

        Assert.That(await Warnings(), Is.EqualTo(2), "one for each quiz admin, once");
        Assert.That(await MembershipTestKit.CountAsync("notifications.user_notifications", $"user_token in ({Admin}, {Resetter})"), Is.EqualTo(2));
        var sent = await TestDatabase.RowAsync("select title::text as t, body::text as b from notifications.notifications");
        Assert.That((sent!["t"], sent["b"]), Is.EqualTo(("Synthetic Mega Quiz", "Episode 2 has no questions. It starts on 3 January 2027 at 9:00 PM (India time).")));
        Assert.That(testing, Is.Not.EqualTo(id), "the quiz in testing, whose episodes have no questions, warns nobody");

        await world.Save(id, body => body["episodes"]![1]!["starts_at"] = "2027-01-03T20:00:00+05:30");
        await RemindAsync();
        Assert.That(await Warnings(), Is.EqualTo(4), "a new start is warned again");
    }

    [Test]
    public async Task The_start_of_an_episode_with_entries_cannot_move_into_the_future()
    {
        var id = await world.CreateLiveMegaAsync();
        world.To(MegaStart(2));
        await world.Score(id, Member, 3);

        var refused = await world.Put(id, body => body["episodes"]![0]!["starts_at"] = MegaStart(3));

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Episode 1 has entries, so its start cannot move into the future.")));
        await world.Save(id, body => body["episodes"]![0]!["starts_at"] = "2027-01-02T20:00:00+05:30");
        await world.Save(id, body => body["episodes"]![2]!["starts_at"] = "2027-01-05T21:00:00+05:30");
    }

    // ---------------------------------------------------------------- TC-M6 to M8

    [Test]
    public async Task A_member_answers_the_started_episodes_in_any_order_on_any_day_until_the_announcement()
    {
        var id = await world.CreateLiveMegaAsync(change: body => body["minimum_episodes"] = 2);
        world.To("2027-01-02T10:00:00+05:30");
        var before = await Overview(id, Member);
        Assert.That(States(before), Is.EqualTo((string[])["upcoming", "upcoming", "upcoming"]));
        Assert.That((Text(before, "title"), Text(before, "ends_at"), Number(before, "minimum"), Number(before, "passed"), Number(before, "can_answer"), before["can_win"]!.GetValue<bool>()),
            Is.EqualTo(("Synthetic Mega Quiz", MegaEnd, 2, 0, 3, true)));

        world.To(MegaStart(3));
        await world.Score(id, Member, 3, 3);
        world.To("2027-01-06T20:59:59+05:30");
        await world.Score(id, Member, 1, 1);

        var during = await Overview(id, Member);
        Assert.That(States(during), Is.EqualTo((string[])["entered", "open", "entered"]));
        Assert.That((Number(during, "passed"), Number(during, "can_answer")), Is.EqualTo((1, 1)));
        var third = during["episodes"]![2]!;
        Assert.That((Number(third, "correct"), Number(third, "questions"), third["passed"]!.GetValue<bool>()), Is.EqualTo((3, 3, true)));

        world.To(MegaEnd);
        var after = await Overview(id, Member);
        Assert.That(States(after), Is.EqualTo((string[])["entered", "closed", "entered"]));
        Assert.That(Number(after, "can_answer"), Is.Zero);
        var late = await world.Enter(id, Member, Answers([]), 2);
        Assert.That((late.Status, late.Detail), Is.EqualTo((HttpStatusCode.Conflict, "This quiz has closed.")));
    }

    [Test]
    public async Task The_overview_answers_for_a_grand_quiz_and_as_the_episode_route_for_testing_and_exclusion()
    {
        var grand = await world.CreateLiveAsync();
        var testing = await world.CreateMegaAsync();
        await CompetitionWorld.AddAsync(923010, "Atlantis");
        await world.Save(grand, body => body["excluded_countries"] = JsonNode.Parse("""["Atlantis"]"""));
        world.To(Start);

        var view = await Overview(grand, Member);
        Assert.That((Text(view, "kind"), view["minimum"], States(view)[0]), Is.EqualTo(("grand", (JsonNode?)null, "open")));
        var barred = await Overview(grand, 923010);
        Assert.That((States(barred)[0], barred["can_win"]!.GetValue<bool>(), Number(barred, "can_answer")), Is.EqualTo(("excluded", false, 0)));
        Assert.That(Text(barred, "reason"), Does.Contain("Atlantis"));
        Assert.That((await world.Send(HttpMethod.Get, $"/competitions/{testing}", caller: Member)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await world.Send(HttpMethod.Get, $"/competitions/{testing}", caller: Admin)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    // ---------------------------------------------------------------- TC-M9, TC-M10, TC-M11

    [Test]
    public async Task A_late_pass_changes_no_winner_drawn_and_counts_for_the_overall_prize()
    {
        var members = await MembersAsync(3);
        var id = await world.CreateLiveMegaAsync(change: body => body["minimum_episodes"] = 2);
        world.To(MegaStart(1));
        await world.Score(id, members[0], 3);
        world.To(MegaStart(2));
        await world.Score(id, members[1], 3, 2);
        var drawn = await world.Draw(id, "daily");
        Assert.That(Daily(drawn), Is.EqualTo((List<(int, int[])>)[(1, [members[0]]), (2, [members[1]]), (3, [])]));

        await world.Score(id, members[2], 3);
        await world.Score(id, members[2], 3, 2);
        var later = await world.Draw(id, "daily");
        Assert.That(Daily(later), Is.EqualTo(Daily(drawn)), "the winners drawn stay, whoever passes later");

        world.To(MegaStart(3));
        await world.Score(id, members[2], 3, 3);
        await world.Draw(id, "daily");
        var overall = await world.Draw(id, "mega");
        Assert.That(Tokens(overall, "mega"), Is.Empty, "the late passer passed all three, but has since won episode 3");
    }

    [Test]
    public async Task An_episode_short_of_different_members_is_named_and_the_draw_fills_the_rest()
    {
        var members = await MembersAsync(1);
        var id = await world.CreateLiveMegaAsync();
        world.To(MegaStart(2));
        await world.Score(id, members[0], 3, 1);
        await world.Score(id, members[0], 3, 2);

        var before = await world.Run(id);
        Assert.That(before["shortage"]?.GetValue<string>(), Is.EqualTo("Not enough different members: episodes 1 and 2 together need 2 winners, but only 1 member can win them."));

        var drawn = await world.Draw(id, "daily");

        Assert.That(Daily(drawn), Is.EqualTo((List<(int, int[])>)[(1, [members[0]]), (2, []), (3, [])]));
        Assert.That(Text(drawn, "message"), Is.EqualTo("Undrawn: episode 2 (1 winner). Nobody else who passed can win, and nobody wins two daily prizes."));
        Assert.That(Number(drawn, "undrawn"), Is.EqualTo(1));
    }

    [Test]
    public async Task Draw_again_replaces_only_the_latest_episode_with_winners()
    {
        var members = await MembersAsync(6);
        var id = await world.CreateLiveMegaAsync();
        Assert.That((await world.TryDraw(id, "daily", again: true)).Detail, Is.EqualTo("No episode has winners yet."));
        world.To(MegaStart(3));
        foreach (var (token, episode) in members.Select((t, i) => (t, i / 2 + 1)))
        {
            await world.Score(id, token, 3, episode);
        }

        var drawn = await world.Draw(id, "daily");
        Assert.That(Number(drawn, "again_episode"), Is.EqualTo(3));
        await world.LeaveOut(id, Daily(drawn)[2].Tokens[0], true);

        var again = await world.Draw(id, "daily", again: true);

        Assert.That(Daily(again)[..2], Is.EqualTo(Daily(drawn)[..2]));
        Assert.That(Daily(again)[2].Tokens, Is.Not.EqualTo(Daily(drawn)[2].Tokens));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_winners", "replaced_at is not null"), Is.EqualTo(1));
    }

    // ---------------------------------------------------------------- TC-M12 to M14

    private static Task EnrolAsync(int token) => TestDatabase.ExecuteAsync(
        "insert into platform.genders (id, name) values (1, 'Male') on conflict do nothing; "
        + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
        + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) "
        + $"values (9981, 'QM-1', 1, 'qmlnk1', 'Quiz Class', 3, {Admin}, 1, 'Offline', 'A', {Admin}) on conflict do nothing; "
        + $"insert into classes.class_students (class_id, token_no, joined_on, status) values (9981, {token}, current_date, 'A')");

    [Test]
    public async Task The_overall_winners_passed_the_minimum_won_no_daily_prize_and_may_be_one_person()
    {
        // 0 to 2 win the daily prizes. 3 passes all three and is a student; 4 is below the minimum; 5 is left out; 6 is of an excluded country.
        var members = await MembersAsync(7);
        var id = await world.CreateLiveMegaAsync();
        await EnrolAsync(members[3]);
        await EnrolAsync(members[4]);
        world.To(MegaStart(1));
        await world.Score(id, members[0], 3, 1);
        world.To(MegaStart(2));
        await world.Score(id, members[1], 3, 2);
        await world.Draw(id, "daily");
        var early = await world.TryDraw(id, "mega");
        Assert.That((early.Status, early.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Every episode needs its winners first. Without winners: episode 3.")));
        world.To(MegaStart(3));
        await world.Score(id, members[2], 3, 3);
        await world.Draw(id, "daily");
        foreach (var episode in (int[])[1, 2, 3])
        {
            foreach (var token in (int[])[members[0], members[3], members[5], members[6]])
            {
                if (token != members[0] || episode > 1)
                {
                    await world.Score(id, token, 3, episode);
                }
            }
        }

        await world.Score(id, members[4], 3, 1);
        await world.Score(id, members[4], 3, 2);
        await world.LeaveOut(id, members[5], true);
        await TestDatabase.ExecuteAsync($"update membership.member_profiles p set country = 'Atlantis' from identity.users u where u.id = p.user_id and u.token = {members[6]}");
        await world.Save(id, body => body["excluded_countries"] = JsonNode.Parse("""["Atlantis"]"""));

        var mega = await world.Draw(id, "mega");
        var student = await world.Draw(id, "mega_student");

        Assert.That(Tokens(mega, "mega"), Is.EqualTo(Of(members[3])), "no minimum means all three episodes");
        Assert.That(Tokens(student, "mega_student"), Is.EqualTo(Of(members[3])), "one person wins both");
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_winners", "episode_id is null and replaced_at is null"), Is.EqualTo(2));
        var repeat = await world.Draw(id, "mega", again: true);
        Assert.That((Tokens(repeat, "mega"), Text(repeat, "message")), Is.EqualTo((Of(members[3]), "The Mega winner is already drawn.")));
        Assert.That((await world.TryDraw(id, "daily", again: true)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Daily(await world.Run(id))[2].Tokens, Is.Not.EqualTo(Of(members[3])), "a holder of an overall prize cannot be drawn for a daily one");
    }

    [Test]
    public async Task The_student_winner_is_enrolled_now_and_a_prize_nobody_can_win_says_so()
    {
        var members = await MembersAsync(2);
        var id = await world.CreateLiveMegaAsync(episodes: 1);
        world.To(MegaStart(1));
        await world.Score(id, members[0], 3);
        await world.Score(id, members[1], 3);
        var daily = Daily(await world.Draw(id, "daily"))[0].Tokens[0];
        var other = members.Single(t => t != daily);
        await EnrolAsync(other);
        await TestDatabase.ExecuteAsync($"update classes.class_students set removed_at = current_date where token_no = {other}");

        var none = await world.Draw(id, "mega_student");

        Assert.That(Tokens(none, "mega_student"), Is.Empty);
        Assert.That(Text(none, "message"), Is.EqualTo("Nobody could be drawn for the TSR student prize: no TSR student who passed at least 1 episode is still without a prize."));
    }

    // ---------------------------------------------------------------- TC-E2-02

    [Test]
    public async Task The_next_quiz_leaves_out_the_last_two_held_episodes_and_the_announcement_counts_as_one()
    {
        var members = await MembersAsync(4);
        var id = await world.CreateLiveMegaAsync();
        foreach (var episode in (int[])[1, 2, 3])
        {
            world.To(MegaStart(episode));
            await world.Score(id, members[episode - 1], 3, episode);
            await world.Draw(id, "daily");
        }

        foreach (var episode in (int[])[1, 2, 3])
        {
            await world.Score(id, members[3], 3, episode);
        }

        world.To(MegaEnd);
        await world.Draw(id, "mega");
        var next = await world.CreateLiveAsync(body =>
        {
            body["registration_at"] = "2027-02-01T09:00:00+05:30";
            body["episodes"]![0]!["starts_at"] = "2027-02-02T21:00:00+05:30";
            body["ends_at"] = "2027-02-02T22:00:00+05:30";
            body["leaves_home_at"] = "2027-02-03T00:00:00+05:30";
        });

        var leftOut = (await world.Run(next))["left_out"]!.AsArray().Select(l => Number(l!, "token"));

        Assert.That(leftOut, Is.EquivalentTo(Of(members[2], members[3])), "the announcement and episode 3");
    }

    // ---------------------------------------------------------------- TC-R29: closing all entries

    [Test]
    public async Task Closed_entries_refuse_a_first_entry_to_every_episode_and_opened_again_the_old_dates_hold()
    {
        var id = await world.CreateLiveMegaAsync();
        world.To(MegaStart(2));
        await world.Score(id, Member, 3);
        await CompetitionWorld.AddAsync(923010);
        var dates = (await world.Read(id))["ends_at"]!.GetValue<string>();

        Assert.That((await world.SetEntries(id, open: false, caller: 923010)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        var closed = await world.SetEntries(id, open: false);

        Assert.That(closed.Status, Is.EqualTo(HttpStatusCode.OK), closed.Body);
        Assert.That((closed.Json!["entries_closed"]!.GetValue<bool>(), Number(closed.Json!, "entries")), Is.EqualTo((true, 1)));
        Assert.That(States(await Overview(id, 923010)), Is.EqualTo((string[])["closed", "closed", "closed"]));
        foreach (var episode in (int[])[1, 2, 3])
        {
            var view = await world.Look(id, 923010, episode);
            Assert.That((Text(view, "state"), view["questions"]), Is.EqualTo(("closed", (JsonNode?)null)));
            var refused = await world.Enter(id, 923010, Answers([]), episode);
            Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "This quiz has closed.")));
        }

        Assert.That(Text(await world.Look(id, Member), "state"), Is.EqualTo("entered"), "an entry made still shows its result");
        Assert.That((await world.Enter(id, Member, Answers([]))).Status, Is.EqualTo(HttpStatusCode.OK), "a repeated send answers with it");
        var home = await Home(923010);
        Assert.That((Text(home, "status"), Text(home, "message")), Is.EqualTo(("ended", "This quiz has closed.")));
        Assert.That(home["episodes"]!["list"]!.AsArray().Select(e => e!["form_id"]), Is.All.Null);
        var copy = await world.Ok(HttpMethod.Post, $"{Admins}/{id}/copy");
        Assert.That((await world.Run(Number(copy, "id")))["entries_closed"]!.GetValue<bool>(), Is.False, "a copy starts open");

        Assert.That((await world.SetEntries(id, open: true)).Status, Is.EqualTo(HttpStatusCode.OK));

        Assert.That((await world.Read(id))["ends_at"]!.GetValue<string>(), Is.EqualTo(dates));
        Assert.That(States(await Overview(id, 923010)), Is.EqualTo((string[])["open", "open", "upcoming"]));
        await world.Score(id, 923010, 3);

        world.To(MegaEnd);
        await world.SetEntries(id, open: false);
        await world.SetEntries(id, open: true);
        Assert.That((await world.Enter(id, 923010, Answers([]), 2)).Detail, Is.EqualTo("This quiz has closed."), "past its end a quiz stays closed");
    }

    [Test]
    public async Task A_grand_quiz_is_drawn_once_its_entries_are_closed_and_a_quiz_in_testing_can_be_closed()
    {
        var id = await world.CreateAsync();
        world.To(Start);
        await world.Score(id, Admin, 3);
        var stale = await world.Send(HttpMethod.Post, $"{Admins}/{id}/entries", new JsonObject { ["open"] = false, ["version"] = 0 });
        Assert.That(stale.Status, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await world.Send(HttpMethod.Post, $"{Admins}/{id}/entries", new JsonObject { ["version"] = 1 })).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));

        Assert.That((await world.SetEntries(id, open: false)).Status, Is.EqualTo(HttpStatusCode.OK));

        Assert.That((await world.Run(id))["draw_offered"]!.GetValue<bool>(), Is.True);
        Assert.That(Winners(await world.Draw(id)), Is.EqualTo(Of(Admin)));
    }

    [Test]
    public async Task Making_a_quiz_live_opens_entries_closed_in_testing()
    {
        var id = await world.CreateAsync();
        await world.SetEntries(id, open: false);

        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));

        Assert.That((await world.Run(id))["entries_closed"]!.GetValue<bool>(), Is.False);
        world.To(Start);
        Assert.That(Text(await Home(Member), "status"), Is.EqualTo("live"));
        await world.Score(id, Member, 3);
    }

    [Test]
    public async Task A_send_to_a_renumbered_episode_is_refused_and_the_one_entry_is_kept()
    {
        var id = await world.CreateMegaAsync(episodes: 5, ready: 2, change: body =>
        {
            body["ends_at"] = "2027-01-10T21:00:00+05:30";
            body["leaves_home_at"] = "2027-01-12T00:00:00+05:30";
        });
        await world.AddQuestions(id, 4);
        await world.AddQuestions(id, 5);
        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        world.To(MegaStart(5));
        var seen = Answers((await world.QuestionIds(id, 4)).Select(question => (question, 1)));
        await world.Save(id, body => body["episodes"]!.AsArray().RemoveAt(2));

        var refused = await world.Enter(id, Member, seen, 4);

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "The episodes of this quiz have changed. Open the quiz again.")), refused.Body);
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries"), Is.Zero);
        await world.Score(id, Member, 3, 3);
        await world.Score(id, Member, 3, 4);
    }

    [Test]
    public async Task An_entry_at_the_moment_of_the_close_is_stored_and_counted_or_refused()
    {
        var members = await MembersAsync(8);
        var id = await world.CreateLiveMegaAsync();
        world.To(MegaStart(1));
        var answers = Answers([]);
        var version = Number(await world.Read(id), "version");
        var entries = members.Select(token => world.Enter(id, token, (JsonObject)answers.DeepClone())).ToList();
        var close = world.Send(HttpMethod.Post, $"{Admins}/{id}/entries", new JsonObject { ["open"] = false, ["version"] = version });

        var replies = await Task.WhenAll(entries);
        var closed = await close;

        Assert.That(closed.Status, Is.EqualTo(HttpStatusCode.OK), closed.Body);
        Assert.That(replies.Select(r => r.Status), Is.All.AnyOf(HttpStatusCode.OK, HttpStatusCode.Conflict));
        var stored = replies.Count(r => r.Status == HttpStatusCode.OK);
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries"), Is.EqualTo(stored));
        Assert.That(Number(closed.Json!, "entries"), Is.EqualTo(stored), "no entry slips in after the admin saw it closed");
    }

    // ---------------------------------------------------------------- Home

    [Test]
    public async Task Home_answers_a_mega_quiz_with_a_form_only_for_an_episode_open_to_the_member()
    {
        var id = await world.CreateLiveMegaAsync(ready: 2);
        world.To("2027-01-01T10:00:00+05:30");
        Assert.That((Text(await Home(Member), "type"), Text(await Home(Member), "status")), Is.EqualTo(("mega", "registered")));
        Assert.That(Text(await Home(Member), "message"), Is.EqualTo("You are registered. The quiz starts on 2 January 2027 at 9:00 PM (India time)."));

        world.To(MegaStart(2));
        var home = await Home(Member);
        var episodes = home["episodes"]!;
        Assert.That((Text(home, "status"), Number(home, "competition_id"), Number(episodes, "total"), Number(episodes, "current_episode")), Is.EqualTo(("live", id, 3, 2)));
        var list = episodes["list"]!.AsArray();
        Assert.That(list.Select(e => Text(e!, "status")), Is.EqualTo((string[])["ended", "live", "upcoming"]));
        Assert.That(list.Select(e => e!["participation"]?["form_base_url"]!.GetValue<string>()), Is.EqualTo((string?[])
            [$"https://app.example.invalid/quiz/{id}/1", $"https://app.example.invalid/quiz/{id}/2", null]));
        Assert.That(list.Select(e => e!["form_id"]?.GetValue<string>()), Is.EqualTo((string?[])["1", "2", null]));

        await world.Score(id, Member, 3, 1);
        world.To(MegaStart(3));
        var forms = (await Home(Member))["episodes"]!["list"]!.AsArray().Select(e => e!["form_id"]?.GetValue<string>());
        Assert.That(forms, Is.EqualTo((string?[])[null, "2", null]), "entered, open, not ready");
        Assert.That((await Home(null))["episodes"]!["list"]!.AsArray().Select(e => e!["participation"]), Is.All.Null);

        world.To(MegaEnd);
        Assert.That(Text(await Home(Member), "status"), Is.EqualTo("ended"));
    }

    [Test]
    public async Task Home_leaves_out_a_mega_quiz_whose_first_episode_has_lost_its_start()
    {
        var id = await world.CreateLiveMegaAsync(ready: 2);
        world.To("2027-01-01T10:00:00+05:30");

        await world.Save(id, body => body["episodes"]![0]!["starts_at"] = null);

        Assert.That((await Home(Member))["competition_id"], Is.Null);
    }

    [Test]
    public async Task The_rules_of_a_mega_quiz_are_public()
    {
        var id = await world.CreateLiveMegaAsync(change: body => body["minimum_episodes"] = 2);

        var rules = (await world.Ok(HttpMethod.Get, $"/competitions/{id}/rules", caller: null)).ToJsonString();

        Assert.That(rules, Does.Contain("until the winner announcement episode on 6 January 2027 at 9:00 PM").And.Contain("1 daily winner for every episode.").And.Contain("at least 2 episodes"));
    }
}
