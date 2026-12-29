using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.CompetitionWorld;

namespace Tsr.Db.Tests;

/// <summary>Going live, taking part, the rules, Home and the announcement of a quiz of our own, against a real database (capabilities/quiz-competition.md).</summary>
[TestFixture]
public sealed class CompetitionEntryTests
{
    private const string Closed = "This quiz has closed.";

    private CompetitionWorld world = null!;

    [SetUp]
    public async Task StartAsync() => world = await CompetitionWorld.StartAsync();

    [TearDown]
    public async Task StopAsync()
    {
        world.Dispose();
        await ClearAsync();
    }

    private static string State(JsonNode view) => view["state"]!.GetValue<string>();

    private static (int Correct, int Questions, bool Passed) Result(JsonNode view) =>
        (view["result"]!["correct"]!.GetValue<int>(), view["result"]!["questions"]!.GetValue<int>(), view["result"]!["passed"]!.GetValue<bool>());

    private async Task<JsonNode> Home(int? member) => await world.Ok(HttpMethod.Get, "/quiz/info", caller: member);

    // ---------------------------------------------------------------- TC-G2-02

    [Test]
    public async Task Going_live_with_one_thing_missing_is_409_and_names_it_and_a_complete_quiz_goes_live()
    {
        var id = await world.CreateAsync(body => body["registration_at"] = null);

        var refused = await world.SetState(id, "live");

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "This quiz cannot be made live yet. Set the day registration opens.")));
        Assert.That((await world.Read(id))["state"]!.GetValue<string>(), Is.EqualTo("testing"));
        await world.Save(id, body => body["registration_at"] = Registration);
        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await world.Read(id))["state"]!.GetValue<string>(), Is.EqualTo("live"));
        world.To(Start);
        Assert.That(State(await world.Look(id, Member)), Is.EqualTo("open"));
        Assert.That((await Home(Member))["competition_id"]!.GetValue<int>(), Is.EqualTo(id));
    }

    [Test]
    public async Task A_mega_quiz_cannot_be_made_live_yet_and_a_member_route_does_not_know_it()
    {
        var id = (await world.Ok(HttpMethod.Post, Admins, new JsonObject { ["kind"] = "mega" }))["id"]!.GetValue<int>();

        var refused = await world.SetState(id, "live");

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "A Mega quiz cannot be made live yet.")));
        Assert.That((await world.Send(HttpMethod.Get, Episode(id))).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await world.Send(HttpMethod.Get, $"/competitions/{id}/rules")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_live_quiz_with_an_entry_cannot_go_back_and_one_without_can()
    {
        var id = await world.CreateLiveAsync();
        Assert.That((await world.SetState(id, "testing")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        world.To(Start);
        await world.Score(id, Member, 3);

        var refused = await world.SetState(id, "testing");

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Conflict), refused.Body);
        Assert.That((await world.Read(id))["state"]!.GetValue<string>(), Is.EqualTo("live"));
    }

    // ---------------------------------------------------------------- TC-R5-02

    [Test]
    public async Task In_testing_members_see_nothing_and_a_quiz_admin_runs_it_and_clears_only_its_own_test_data()
    {
        var other = await world.CreateLiveAsync(body => body["title"] = "Other");
        var id = await world.CreateAsync();
        world.To(Start);
        await world.Score(other, Member, 3);

        foreach (var (method, path, body) in new (HttpMethod, string, JsonObject?)[]
        {
            (HttpMethod.Get, Episode(id), null), (HttpMethod.Post, Episode(id) + "/entry", Answers([])), (HttpMethod.Get, $"/competitions/{id}/rules", null),
        })
        {
            var hidden = await world.Send(method, path, body, Member);
            var unknown = await world.Send(method, path.Replace($"/{id}/", "/999/", StringComparison.Ordinal), body, Member);
            Assert.That((hidden.Status, hidden.Body), Is.EqualTo((HttpStatusCode.NotFound, unknown.Body)), path);
        }

        Assert.That((await world.Send(HttpMethod.Get, $"/competitions/{id}/rules", caller: null)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        await world.Save(other, body => body["leaves_home_at"] = Start);
        Assert.That((await Home(Member))["status"]!.GetValue<string>(), Is.EqualTo("offline"), "members see nothing of a quiz in testing");
        Assert.That((await Home(Admin))["competition_id"]!.GetValue<int>(), Is.EqualTo(id));

        await world.Score(id, Admin, 3);
        world.To(End);
        Assert.That(Winners(await world.Draw(id)), Is.EqualTo(Of(Admin)));

        var refused = await world.Send(HttpMethod.Post, $"{Admins}/{id}/test-entries/clear", caller: Admin);
        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden), refused.Body);
        var cleared = await world.Ok(HttpMethod.Post, $"{Admins}/{id}/test-entries/clear", caller: Resetter);
        Assert.That((cleared["entries"]!.GetValue<int>(), Winners(cleared).Length), Is.EqualTo((0, 0)));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries"), Is.EqualTo(1), "the other quiz keeps its entry");
        Assert.That((await world.Send(HttpMethod.Post, $"{Admins}/{other}/test-entries/clear", caller: Resetter)).Status, Is.EqualTo(HttpStatusCode.Conflict), "a live quiz is not cleared");
    }

    [Test]
    public async Task A_quiz_with_test_entries_is_made_live_only_after_they_are_cleared()
    {
        var id = await world.CreateAsync();
        world.To(Start);
        await world.Score(id, Admin, 1);

        var refused = await world.SetState(id, "live");

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Clear the test entries first.")));
    }

    // ---------------------------------------------------------------- TC-R6-02

    [Test]
    public async Task An_entry_a_second_before_and_after_a_changed_end_follows_the_new_end()
    {
        var id = await world.CreateLiveAsync();
        await CompetitionWorld.AddAsync(923010);
        await CompetitionWorld.AddAsync(923011);
        await CompetitionWorld.AddAsync(923012);
        var ids = await world.QuestionIds(id);

        await world.Save(id, body => body["ends_at"] = "2027-01-02T21:30:00+05:30");
        world.To("2027-01-02T21:30:01+05:30");
        Assert.That((await world.Enter(id, 923010, Answers([(ids[0], 1)]))).Detail, Is.EqualTo(Closed), "an earlier end applies at once");
        world.To("2027-01-02T21:29:59+05:30");
        Assert.That((await world.Enter(id, 923011, Answers([(ids[0], 1)]))).Status, Is.EqualTo(HttpStatusCode.OK));
        await world.Save(id, body => body["ends_at"] = "2027-01-02T23:00:00+05:30");
        world.To("2027-01-02T22:59:59+05:30");
        Assert.That((await world.Enter(id, 923012, Answers([(ids[0], 1)]))).Status, Is.EqualTo(HttpStatusCode.OK), "a later end too");
    }

    // ---------------------------------------------------------------- TC-R9-01, TC-R10-01, TC-R12-01

    [Test]
    public async Task Two_sends_at_the_same_moment_give_one_entry_and_a_later_one_answers_with_it_also_after_the_end()
    {
        var id = await world.CreateLiveAsync();
        world.To(Start);
        var ids = await world.QuestionIds(id);
        var first = Answers([(ids[0], 1), (ids[1], 2), (999999, 1)]);

        var both = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => world.Enter(id, Member, first)));

        Assert.That(both.Select(r => r.Status).Distinct(), Is.EqualTo((List<HttpStatusCode>)[HttpStatusCode.OK]), both[0].Body);
        Assert.That(both.Select(r => r.Json!["result"]!.ToJsonString()).Distinct().Count(), Is.EqualTo(1));
        Assert.That(Result(both[0].Json!), Is.EqualTo((2, 3, true)), "an unanswered question is wrong, an unknown one ignored");
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'assessment.competition_entered'"), Is.EqualTo(1));
        var payload = await TestDatabase.RowAsync("select payload::text as p from platform.outbox where event_type = 'assessment.competition_entered'");
        Assert.That(payload!["p"], Does.Contain("\"token\": 923004").And.Not.Contain("answer").And.Not.Contain("correct").And.Not.Contain("score"));

        world.To("2027-01-03T00:00:00+05:30");
        var again = await world.Enter(id, Member, Answers([(ids[0], 3)]));
        Assert.That((again.Status, again.Json!["result"]!.ToJsonString()), Is.EqualTo((HttpStatusCode.OK, both[0].Json!["result"]!.ToJsonString())));
        Assert.That(State(await world.Look(id, Member)), Is.EqualTo("entered"));
    }

    // ---------------------------------------------------------------- TC-R11-01, TC-R13-01

    [Test]
    public async Task No_question_before_the_start_no_entry_after_the_end_and_no_correct_option_before_entering()
    {
        var id = await world.CreateLiveAsync();
        var ids = await world.QuestionIds(id);

        world.To("2027-01-02T20:59:59+05:30");
        var before = await world.Look(id, Member);
        Assert.That((State(before), before["questions"]), Is.EqualTo(("upcoming", (JsonNode?)null)));
        Assert.That((before["starts_at"]!.GetValue<string>(), before["ends_at"]!.GetValue<string>(), before["server_time"]!.GetValue<string>()), Is.EqualTo((Start, End, "2027-01-02T20:59:59+05:30")));
        Assert.That((await world.Enter(id, Member, Answers([]))).Detail, Is.EqualTo("This quiz has not opened yet."));

        world.To(Start);
        var open = await world.Look(id, Member);
        Assert.That((State(open), open["questions"]!.AsArray().Count, open["result"]), Is.EqualTo(("open", 3, (JsonNode?)null)));
        Assert.That(open.ToJsonString(), Does.Not.Contain("correct_option"));
        var wrong = await world.Enter(id, Member, Answers([(ids[0], 4)]));
        Assert.That(wrong.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), wrong.Body);

        world.To(End);
        var late = await world.Enter(id, Member, Answers([(ids[0], 1)]));
        Assert.That((late.Status, late.Detail), Is.EqualTo((HttpStatusCode.Conflict, Closed)));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries"), Is.Zero);
        Assert.That((State(await world.Look(id, Member)), (await world.Look(id, Member))["questions"]), Is.EqualTo(("closed", (JsonNode?)null)));
        Assert.That((await world.Send(HttpMethod.Get, Episode(id), caller: null)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await world.Send(HttpMethod.Get, $"/competitions/{id}/episodes/2", caller: Member)).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task After_entering_a_member_sees_their_option_and_the_correct_one()
    {
        var id = await world.CreateLiveAsync();
        world.To(Start);
        var ids = await world.QuestionIds(id);

        var entered = (await world.Enter(id, Member, Answers([(ids[0], 2)]))).Json!;

        var first = entered["result"]!["answers"]![0]!;
        Assert.That((first["text"]!.GetValue<string>(), first["your_option"]!.GetValue<int>(), first["correct_option"]!.GetValue<int>()), Is.EqualTo(("One?", 2, 1)));
        Assert.That(entered["result"]!["answers"]![1]!["your_option"], Is.Null);
    }

    // ---------------------------------------------------------------- TC-R7-01

    [Test]
    public async Task With_entries_a_change_of_questions_needs_a_confirmation_and_scores_every_entry_again()
    {
        var id = await world.CreateLiveAsync();
        world.To(Start);
        await world.Score(id, Member, 1);
        var ids = await world.QuestionIds(id);
        JsonObject[] Same() => [Question("One?", 1, id: ids[0]), Question("Two?", 2, id: ids[1]), Question("Three?", 3, id: ids[2])];

        Assert.That((await world.PutQuestions(id, false, Same())).Status, Is.EqualTo(HttpStatusCode.OK), "nothing changed, nothing to confirm");
        Assert.That(await world.QuestionIds(id), Is.EqualTo(ids), "a kept question keeps its id");

        var text = Same();
        text[0]["text"] = "Once?";
        var unconfirmed = await world.PutQuestions(id, false, text);
        Assert.That((unconfirmed.Status, unconfirmed.Detail), Is.EqualTo((HttpStatusCode.Conflict, "This quiz has 1 entry. Confirm that you want to change its questions.")));
        Assert.That((await world.PutQuestions(id, true, text)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Result(await world.Look(id, Member)), Is.EqualTo((1, 3, false)), "a text correction changes no score");

        var corrected = Same();
        corrected[1]["correct_option"] = 3;
        corrected[1]["options"]!.AsArray().Add("A fourth");
        Assert.That((await world.PutQuestions(id, true, corrected)).Status, Is.EqualTo(HttpStatusCode.OK), "an option may be added at the end");
        Assert.That(Result(await world.Look(id, Member)), Is.EqualTo((2, 3, true)), "the member's wrong answer 3 is now right");

        var fewer = corrected.ToArray();
        fewer[1] = Question("Two?", 1, 3, ids[1]);
        var removedOption = await world.PutQuestions(id, true, fewer);
        Assert.That((removedOption.Status, removedOption.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Members are already answering this quiz, so an option cannot be removed. You can add one at the end.")));
        var added = await world.PutQuestions(id, true, [.. corrected, Question("Four?", 1)]);
        Assert.That((added.Status, added.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Members are already answering this quiz, so a question cannot be added.")));

        Assert.That((await world.PutQuestions(id, true, corrected[0], corrected[1])).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Result(await world.Look(id, Member)), Is.EqualTo((2, 2, true)), "a removed question scores every entry again");
        var unknown = await world.PutQuestions(id, true, Question("One?", 1, id: 999999));
        Assert.That(unknown.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), unknown.Body);
    }

    [TestCase(new[] { 0, 2, 3, -1 }, TestName = "With_entries_an_option_removed_and_another_added_is_refused")]
    [TestCase(new[] { 1, 0, 2, 3 }, TestName = "With_entries_two_options_swapped_are_refused")]
    public async Task With_entries_an_option_cannot_move_to_another_place(int[] order)
    {
        var id = await world.CreateLiveAsync();
        world.To(Start);
        await world.Score(id, Member, 1);
        var ids = await world.QuestionIds(id);
        JsonObject[] Four() => [Question("One?", 1, 4, ids[0]), Question("Two?", 2, id: ids[1]), Question("Three?", 3, id: ids[2])];
        Assert.That((await world.PutQuestions(id, true, Four())).Status, Is.EqualTo(HttpStatusCode.OK), "a fourth option at the end");

        var moved = Four();
        var options = moved[0]["options"]!.AsArray();
        string[] texts = [.. options.Select(o => o!.GetValue<string>())];
        moved[0]["options"] = new JsonArray([.. order.Select(n => (JsonNode)JsonValue.Create(n < 0 ? "A new one" : texts[n])!)]);
        var refused = await world.PutQuestions(id, true, moved);

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Members are already answering this quiz, so an option cannot be moved. Correct its text where it stands, or add one at the end.")));
        var reworded = Four();
        reworded[0]["options"]![1] = "Spelled right";
        Assert.That((await world.PutQuestions(id, true, reworded)).Status, Is.EqualTo(HttpStatusCode.OK), "a text correction in place");
    }

    [Test]
    public async Task Once_the_live_quiz_is_being_answered_its_questions_keep_their_shape_without_any_entry()
    {
        var id = await world.CreateLiveAsync();
        world.To(Start);
        var ids = await world.QuestionIds(id);
        JsonObject[] Same() => [Question("One?", 1, id: ids[0]), Question("Two?", 2, id: ids[1]), Question("Three?", 3, id: ids[2])];

        var reordered = Same();
        var options = reordered[0]["options"]!.AsArray();
        reordered[0]["options"] = new JsonArray(options[1]!.DeepClone(), options[0]!.DeepClone(), options[2]!.DeepClone());
        var moved = await world.PutQuestions(id, false, reordered);
        Assert.That((moved.Status, moved.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Members are already answering this quiz, so an option cannot be moved. Correct its text where it stands, or add one at the end.")));
        var replaced = await world.PutQuestions(id, false, Same()[0], Same()[1], Question("Another?", 1));
        Assert.That((replaced.Status, replaced.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Members are already answering this quiz, so a question cannot be added.")));
        var fewer = Same();
        fewer[0]["options"]!.AsArray().RemoveAt(2);
        var removed = await world.PutQuestions(id, false, fewer);
        Assert.That((removed.Status, removed.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Members are already answering this quiz, so an option cannot be removed. You can add one at the end.")));

        var corrected = Same();
        corrected[0]["text"] = "Once?";
        corrected[1]["correct_option"] = 1;
        Assert.That((await world.PutQuestions(id, false, corrected)).Status, Is.EqualTo(HttpStatusCode.OK), "a text and the correct option, with nothing to confirm");
        Assert.That((await world.PutQuestions(id, false, corrected[0], corrected[1])).Status, Is.EqualTo(HttpStatusCode.OK), "a question may be removed");
    }

    [Test]
    public async Task Before_its_start_a_live_quiz_takes_any_change_of_questions()
    {
        var id = await world.CreateLiveAsync();
        var ids = await world.QuestionIds(id);
        var first = Question("One?", 1, 2, ids[0]);
        first["options"] = new JsonArray("One? option 2", "One? option 1");

        var changed = await world.PutQuestions(id, false, first, Question("Another?", 1));

        Assert.That(changed.Status, Is.EqualTo(HttpStatusCode.OK), changed.Body);
    }

    [Test]
    public async Task An_episode_with_entries_cannot_be_removed()
    {
        var id = (await world.Ok(HttpMethod.Post, Admins, new JsonObject { ["kind"] = "mega" }))["id"]!.GetValue<int>();
        await world.Save(id, body => body["episodes"]!.AsArray().Add(new JsonObject()));
        await TestDatabase.ExecuteAsync(
            $"insert into assessment.competition_entries (episode_id, token, answers, correct, questions, entered_at) select id, 923004, '{{}}', 0, 0, now() from assessment.competition_episodes where competition_id = {id} and number = 2");

        var refused = await world.Put(id, body => body["episodes"]!.AsArray().RemoveAt(1));

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "Episode 2 has entries, so it cannot be removed.")));
    }

    // ---------------------------------------------------------------- TC-E1 to E4

    [Test]
    public async Task A_member_of_an_excluded_country_is_told_before_any_question_and_cannot_enter()
    {
        var id = await world.CreateLiveAsync(body => body["excluded_countries"] = JsonNode.Parse("""["atlantis "]"""));
        await CompetitionWorld.AddAsync(923010, "Atlantis");
        const string Sentence = "We're sorry, you can't enter this quiz. It is held from India, and the Indian laws that apply to us do not let us accept entries from Atlantis. If this is not where you live, please correct your profile.";

        foreach (var at in new[] { "2027-01-02T20:00:00+05:30", Start })
        {
            world.To(at);
            var view = await world.Look(id, 923010);
            Assert.That((State(view), view["can_win"]!.GetValue<bool>(), view["reason"]!.GetValue<string>(), view["questions"]), Is.EqualTo(("excluded", false, Sentence, (JsonNode?)null)));
        }

        var refused = await world.Enter(id, 923010, Answers([]));
        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Forbidden, Sentence)));
        var home = await Home(923010);
        Assert.That((home["can_take_part"]!.GetValue<bool>(), home["message"]!.GetValue<string>()), Is.EqualTo((false, Sentence)));
        Assert.That((await Home(Member))["can_take_part"]!.GetValue<bool>(), Is.True);
    }

    [Test]
    public async Task A_member_without_a_name_or_a_country_cannot_enter_or_win_and_an_entry_made_keeps_its_result()
    {
        var id = await world.CreateLiveAsync();
        foreach (var token in new[] { 923010, 923011, 923012, 923013 })
        {
            await CompetitionWorld.AddAsync(token);
        }

        await Blank("name", 923010);
        await Blank("country", 923011);
        world.To(Start);
        const string Sentence = "Please complete your profile first. We need your name and country before you can take part.";

        foreach (var token in new[] { 923010, 923011 })
        {
            var view = await world.Look(id, token);
            Assert.That((State(view), view["can_win"]!.GetValue<bool>(), view["reason"]!.GetValue<string>(), view["questions"]), Is.EqualTo(("excluded", false, Sentence, (JsonNode?)null)));
            var refused = await world.Enter(id, token, Answers([]));
            Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Forbidden, Sentence)));
            var home = await Home(token);
            Assert.That((home["can_take_part"]!.GetValue<bool>(), home["message"]!.GetValue<string>()), Is.EqualTo((false, Sentence)));
        }

        await world.Score(id, 923012, 3);
        await world.Score(id, 923013, 3);
        await Blank("name", 923012);
        var entered = await world.Look(id, 923012);
        Assert.That((State(entered), Result(entered).Correct), Is.EqualTo(("entered", 3)));
        world.To(End);
        Assert.That(CompetitionWorld.Winners(await world.Draw(id)), Is.EqualTo((List<int>)[923013]));
    }

    private static Task Blank(string column, int token) =>
        TestDatabase.ExecuteAsync($"update membership.member_profiles p set {column} = '' from identity.users u where u.id = p.user_id and u.token = {token}");

    [Test]
    public async Task A_recent_winner_and_a_member_left_out_by_hand_enter_and_are_told_why_they_cannot_win()
    {
        var id = await world.CreateLiveAsync(body => body["recent_winner_episodes"] = 1);
        await CompetitionWorld.AddAsync(923010);
        await CompetitionWorld.AddAsync(923011);
        await GoogleQuiz(("2026-12-20 19:00:00", 923010));
        world.To(Start);

        var recent = await world.Look(id, 923010);
        Assert.That((State(recent), recent["can_win"]!.GetValue<bool>(), recent["reason"]!.GetValue<string>(), recent["questions"]!.AsArray().Count), Is.EqualTo(
            ("open", false, "Congratulations on your recent win! You're welcome to take part and see your score. So that prizes reach more people, you're not in the draw this time.", 3)));
        Assert.That((await Home(923010))["can_take_part"]!.GetValue<bool>(), Is.True);

        Assert.That((await world.LeaveOut(id, 923011, true)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await world.Look(id, 923011))["reason"]!.GetValue<string>(), Is.EqualTo("You're welcome to take part and see your score. You're not in the draw this time."));
        Assert.That((await world.LeaveOut(id, 923010, false)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await world.Look(id, 923010))["can_win"]!.GetValue<bool>(), Is.True, "the choice by hand wins");
        Assert.That((await world.Look(id, Member))["can_win"]!.GetValue<bool>(), Is.True);
        Assert.That((await world.LeaveOut(id, 999999, true)).Detail, Is.EqualTo("No member has this number."));
    }

    [Test]
    public async Task The_last_two_episodes_are_taken_across_our_own_quizzes_and_googles_and_0_leaves_nobody_out()
    {
        foreach (var token in Of(923010, 923011, 923012))
        {
            await CompetitionWorld.AddAsync(token);
        }

        // Ours on 26 December with winner 923011, Google's on 20 December (923010) and 27 December (923012).
        var earlier = await world.CreateLiveAsync(body =>
        {
            body["registration_at"] = "2026-12-20T09:00:00+05:30";
            body["episodes"]![0]!["starts_at"] = "2026-12-26T19:00:00+05:30";
            body["ends_at"] = "2026-12-26T21:00:00+05:30";
            body["leaves_home_at"] = "2026-12-27T00:00:00+05:30";
        });
        world.To("2026-12-26T20:00:00+05:30");
        await world.Score(earlier, 923011, 3);
        world.To("2026-12-26T21:00:00+05:30");
        Assert.That(Winners(await world.Draw(earlier)), Is.EqualTo(Of(923011)));
        await GoogleQuiz(("2026-12-20 19:00:00", 923010), ("2026-12-27 19:00:00", 923012));
        var testing = await world.CreateAsync(body => body["recent_winner_episodes"] = 3);
        var id = await world.CreateLiveAsync();
        world.To(Start);

        Assert.That(LeftOut(await world.Run(id)), Is.EquivalentTo((List<(int, string)>)[(923011, "recent_winner"), (923012, "recent_winner")]), "2 when new");
        Assert.That(LeftOut(await world.Run(testing)).Select(l => l.Token), Is.EquivalentTo(Of(923010, 923011, 923012)), "a quiz in testing is never a source, and 3 takes all three");
        await world.Save(id, body => body["recent_winner_episodes"] = 0);
        Assert.That(LeftOut(await world.Run(id)), Is.Empty);
    }

    private static (int Token, string Reason)[] LeftOut(JsonNode run) =>
        [.. run["left_out"]!.AsArray().Select(l => (l!["token"]!.GetValue<int>(), l["reason"]!.GetValue<string>()))];

    /// <summary>The Google quiz as <c>quiz_state</c> holds it: one episode for each winner given, starting at that India time.</summary>
    private static async Task GoogleQuiz(params (string Start, int Winner)[] episodes)
    {
        var settings = new JsonObject { ["mode"] = "offline", ["quiz_type"] = "Grand", ["episodes"] = new JsonObject() };
        var winners = new JsonObject();
        foreach (var (episode, number) in episodes.Select((e, i) => (e, (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))))
        {
            settings["episodes"]![number] = new JsonObject { ["start"] = episode.Start, ["stop"] = episode.Start };
            winners[number] = new JsonArray(new JsonObject { ["token"] = episode.Winner });
        }

        // Saved "tomorrow": GET /quiz/info keeps a saved copy under a minute old and reads no sheet.
        await TestDatabase.ExecuteAsync(
            "insert into assessment.quiz_state (name, document, updated_at) values "
            + $"('settings', {MembershipTestKit.Quote(settings.ToJsonString())}, '2027-01-09'), ('winners', {MembershipTestKit.Quote(winners.ToJsonString())}, now())");
    }

    // ---------------------------------------------------------------- TC-E5 to E8

    [Test]
    public async Task The_rules_are_public_with_this_quizs_values_and_no_excluded_member()
    {
        var id = await world.CreateLiveAsync(body =>
        {
            body["excluded_countries"] = JsonNode.Parse("""["Atlantis"]""");
            body["rules_text"] = "Synthetic words of the team.";
        });
        await CompetitionWorld.AddAsync(923010);
        await world.LeaveOut(id, 923010, true);

        var rules = await world.Ok(HttpMethod.Get, $"/competitions/{id}/rules", caller: null);
        var text = rules.ToJsonString();

        Assert.That(rules["title"]!.GetValue<string>(), Is.EqualTo("Rules of Synthetic Grand Quiz"));
        Assert.That(text, Does.Contain("The quiz is open from 2 January 2027 at 9:00 PM to 2 January 2027 at 10:30 PM (India time). Entries after that are not accepted."));
        Assert.That(text, Does.Contain("You pass an episode with 2 or more correct answers out of 3."));
        Assert.That(text, Does.Contain("Prizes: First (1 winner), Second (2 winners)"));
        Assert.That(text, Does.Contain("Atlantis").And.Contain("Synthetic words of the team.").And.Contain("the last 2 episodes"));
        Assert.That(text, Does.Not.Contain("923010").And.Not.Contain("quiz 9"));
        await world.Save(id, body =>
        {
            body["excluded_countries"] = new JsonArray();
            body["recent_winner_episodes"] = 0;
            body["rules_text"] = "";
        });
        var bare = (await world.Ok(HttpMethod.Get, $"/competitions/{id}/rules", caller: null)).ToJsonString();
        Assert.That(bare, Does.Not.Contain("Countries that cannot take part").And.Not.Contain("Winners of recent episodes").And.Not.Contain("words of the team"));
    }

    [Test]
    public async Task The_two_new_settings_are_saved_copied_and_checked()
    {
        var id = await world.CreateAsync();
        var fresh = await world.Read(id);
        Assert.That((fresh["recent_winner_episodes"]!.GetValue<int>(), fresh["rules_text"]!.GetValue<string>()), Is.EqualTo((2, "")));

        Assert.That((await world.Put(id, b => b["recent_winner_episodes"] = 31)).Detail, Is.EqualTo("Past episodes whose winners are left out: give a number from 0 to 30."));
        Assert.That((await world.Put(id, b => b["rules_text"] = new string('a', 5001))).Detail, Is.EqualTo("The added rules text can be at most 5000 characters."));
        await world.Save(id, b => (b["recent_winner_episodes"], b["rules_text"]) = (5, "Own"));
        var copy = await world.Ok(HttpMethod.Post, $"{Admins}/{id}/copy");
        Assert.That((copy["recent_winner_episodes"]!.GetValue<int>(), copy["rules_text"]!.GetValue<string>()), Is.EqualTo((5, "Own")));
    }

    // ---------------------------------------------------------------- R15, TC-R24-02

    [Test]
    public async Task Home_answers_our_live_quiz_in_the_shape_an_installed_app_reads()
    {
        var id = await world.CreateLiveAsync();

        world.To("2027-01-01T10:00:00+05:30");
        var out_ = await Home(null);
        Assert.That((out_["type"]!.GetValue<string>(), out_["name"]!.GetValue<string>(), out_["status"]!.GetValue<string>(), out_["competition_id"]!.GetValue<int>()), Is.EqualTo(("grand", "Synthetic Grand Quiz", "upcoming", id)));
        Assert.That((await Home(Member))["status"]!.GetValue<string>(), Is.EqualTo("registered"));
        Assert.That((await Home(Member))["message"]!.GetValue<string>(), Does.StartWith("You are registered.").And.Contain("2 January 2027 at 9:00 PM"));

        world.To(Start);
        var live = await Home(Member);
        Assert.That(live["status"]!.GetValue<string>(), Is.EqualTo("live"));
        var episode = live["episodes"]!["list"]![0]!;
        Assert.That(episode["form_id"]!.GetValue<string>(), Is.Not.Empty);
        Assert.That(episode["participation"]!["form_base_url"]!.GetValue<string>(), Is.EqualTo($"https://app.example.invalid/quiz/{id}/1"));
        Assert.That(live["rules_url"]!.GetValue<string>(), Is.EqualTo($"https://app.example.invalid/quiz/{id}/rules"));
        Assert.That((await Home(null))["episodes"]!["list"]![0]!["participation"], Is.Null);
        Assert.That(await MembershipTestKit.CountAsync("assessment.quiz_state"), Is.Zero, "our quiz reads no Google sheet");

        world.To(Leaves);
        Assert.That((await Home(Member))["status"]!.GetValue<string>(), Is.EqualTo("offline"));
    }

    [Test]
    public async Task With_a_live_google_quiz_and_ours_in_testing_everyone_sees_googles()
    {
        await world.CreateAsync();
        await TestDatabase.ExecuteAsync(
            """
            insert into assessment.quiz_state (name, document, updated_at) values ('settings',
              '{"mode":"Live","quiz_type":"Grand","quiz_title":"Google quiz","quiz_registration":"2027-01-01 00:00:00","quiz_stop":"2027-01-09 00:00:00",
                "episodes":{"1":{"start":"2027-01-03 19:00:00","stop":"2027-01-03 20:00:00","form_id":"SYNTH"}}}', '2027-01-09')
            """);
        world.To(Start);

        Assert.That((await Home(Member))["name"]!.GetValue<string>(), Is.EqualTo("Google quiz"));
        Assert.That((await Home(Admin))["name"]!.GetValue<string>(), Is.EqualTo("Google quiz"));
    }

    // ---------------------------------------------------------------- the announcement

    private static async Task<(long Inbox, long Pushes)> Announced() =>
        (await MembershipTestKit.CountAsync("notifications.notifications"), await MembershipTestKit.CountAsync("platform.outbound_messages"));

    private static Task Device() => TestDatabase.ExecuteAsync($"insert into notifications.user_devices (token, device_id) values ({Member}, 'dev-923004')");

    [Test]
    public async Task Going_live_announces_the_quiz_to_every_member_once()
    {
        await Device();
        var id = await world.CreateAsync();
        Assert.That(await Announced(), Is.EqualTo((0L, 0L)), "nothing for a quiz in testing");

        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));

        Assert.That(await Announced(), Is.EqualTo((1L, 1L)));
        var sent = await TestDatabase.RowAsync("select title::text as t, body::text as b, action_link::text as l, target_audience_criteria::text as c from notifications.notifications");
        Assert.That((sent!["t"], sent["b"], sent["l"]), Is.EqualTo((
            "Synthetic Grand Quiz", "Grand Quiz: registration opens 1 January 2027 at 9:00 AM, starts 2 January 2027 at 9:00 PM.", "/home/quiz")));
        Assert.That(sent["c"], Does.Contain("REGISTERED_MEMBERS"));
        var push = await TestDatabase.RowAsync("select payload::text as p, dedupe_key::text as k from platform.outbound_messages");
        Assert.That(push!["p"], Does.Contain("quiz_announcement").And.Contain("/home/quiz"));
        Assert.That(push["k"], Does.StartWith($"quiz-announce:competition:{id}:"), "one key for each device");

        await world.Save(id, body => body["ends_at"] = "2027-01-02T23:00:00+05:30");
        Assert.That((await world.SetState(id, "testing")).Status, Is.EqualTo(HttpStatusCode.OK));
        await world.Save(id, body => body["title"] = "Renamed");
        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Announced(), Is.EqualTo((1L, 1L)), "neither a later save nor a second time sends more");
    }

    [Test]
    public async Task A_refused_make_live_announces_nothing()
    {
        await Device();
        var id = await world.CreateAsync(body => body["registration_at"] = null);

        Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.Conflict));

        Assert.That(await Announced(), Is.EqualTo((0L, 0L)));
    }

    [Test]
    public async Task A_failing_announcement_does_not_undo_going_live()
    {
        await Device();
        var id = await world.CreateAsync();
        await TestDatabase.ExecuteAsync(
            """
            create function notifications.refuse_test() returns trigger language plpgsql as $$ begin raise exception 'refused by the test'; end $$;
            create trigger refuse_test before insert on notifications.notifications for each row execute function notifications.refuse_test();
            """);
        try
        {
            Assert.That((await world.SetState(id, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("drop trigger refuse_test on notifications.notifications; drop function notifications.refuse_test();");
        }

        Assert.That((await world.Read(id))["state"]!.GetValue<string>(), Is.EqualTo("live"));
        Assert.That(await Announced(), Is.EqualTo((0L, 0L)), "the push goes with the inbox copy");
    }
}
