using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using Tsr.Shared.Api;
using static Tsr.Db.Tests.CompetitionWorld;

namespace Tsr.Db.Tests;

/// <summary>The draw and the run report of a Grand quiz of our own, and the extra-student link's move of a quiz's records (capabilities/quiz-competition.md).</summary>
[TestFixture]
public sealed class CompetitionDrawTests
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

    /// <summary>A live quiz with members 923010 on, each with the number of correct answers given; the clock stands in the episode.</summary>
    private async Task<int> EnteredAsync(params int[] correct)
    {
        var id = await world.CreateLiveAsync();
        world.To(Start);
        foreach (var (score, index) in correct.Select((c, i) => (c, i)))
        {
            await CompetitionWorld.AddAsync(923010 + index, city: "bombay");
            await world.Score(id, 923010 + index, score);
        }

        return id;
    }

    // ---------------------------------------------------------------- TC-R19, TC-R20

    [Test]
    public async Task A_draw_is_offered_after_the_end_and_draws_among_those_who_passed()
    {
        var id = await EnteredAsync(3, 2, 2, 1, 0);
        var early = await world.Send(HttpMethod.Post, $"{Admins}/{id}/draw", new JsonObject { ["again"] = false });
        Assert.That((early.Status, early.Detail), Is.EqualTo((HttpStatusCode.Conflict, "The quiz has not ended yet. Draw the winners once it has.")));
        Assert.That((await world.Run(id))["draw_offered"]!.GetValue<bool>(), Is.False);

        world.To(End);
        var run = await world.Draw(id);

        Assert.That((run["entries"]!.GetValue<int>(), run["passed"]!.GetValue<int>(), run["can_win"]!.GetValue<int>()), Is.EqualTo((5, 3, 3)));
        Assert.That(Winners(run), Is.EquivalentTo(Of(923010, 923011, 923012)));
        Assert.That(run["prizes"]!.AsArray().Select(p => (p!["prize"]!.GetValue<int>(), p["label"]!.GetValue<string>(), p["winners"]!.AsArray().Count)), Is.EqualTo((List<(int, string, int)>)[(1, "First", 1), (2, "Second", 2)]));
        var winner = run["prizes"]![0]!["winners"]![0]!;
        Assert.That((winner["name"]!.GetValue<string>(), winner["city"]!.GetValue<string>(), winner["place"]!.GetValue<int>()), Is.EqualTo(($"Quiz {winner["token"]}", "Mumbai, India", 1)));
        Assert.That(run["message"], Is.Null);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "payload::text like '%923010%' and event_type = 'assessment.competition_changed'"), Is.Zero);
    }

    [Test]
    public async Task Too_few_who_can_win_leaves_prizes_undrawn_and_a_later_draw_fills_only_the_gap()
    {
        var id = await EnteredAsync(3, 0);
        world.To(End);

        var run = await world.Draw(id);

        Assert.That(Winners(run), Is.EqualTo(Of(923010)));
        Assert.That(run["undrawn"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(run["message"]!.GetValue<string>(), Is.EqualTo("2 prizes stay undrawn: of 2 entries, 1 passed and 1 can win, and nobody wins twice."));

        var ids = await world.QuestionIds(id);
        Assert.That((await world.PutQuestions(id, true,
            Question("One?", 2, id: ids[0]), Question("Two?", 3, id: ids[1]), Question("Three?", 1, id: ids[2]))).Status, Is.EqualTo(HttpStatusCode.OK));
        var corrected = await world.Run(id);
        Assert.That((Winners(corrected).Length, corrected["no_longer_pass"]!.GetValue<int>()), Is.EqualTo((1, 1)), "the winner stays and no longer passes");

        var filled = await world.Draw(id);

        Assert.That(Winners(filled), Is.EqualTo(Of(923010, 923011)), "the place drawn stays, only the gap is filled");
        var again = await world.Draw(id, again: true);
        Assert.That(Winners(again), Is.EqualTo(Of(923011)));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_winners", "replaced_at is not null and replaced_by = 923001"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_winners", "replaced_at is null"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_second_draw_with_nobody_to_draw_keeps_the_winners_and_says_why()
    {
        var id = await EnteredAsync(3);
        world.To(End);
        await world.Draw(id);
        await world.LeaveOut(id, 923010, true);

        var again = await world.Draw(id, again: true);

        Assert.That(Winners(again), Is.EqualTo(Of(923010)));
        Assert.That(again["message"]!.GetValue<string>(), Does.StartWith("Nobody could be drawn, so the winners stay."));
    }

    [Test]
    public async Task The_excluded_and_the_left_out_are_never_drawn_and_only_a_quiz_admin_runs_it()
    {
        var id = await EnteredAsync(3, 3, 3);
        await world.LeaveOut(id, 923010, true);
        await TestDatabase.ExecuteAsync(
            "update membership.member_profiles p set country = 'Atlantis' from identity.users u where u.id = p.user_id and u.token = 923011");
        await world.Save(id, body => body["excluded_countries"] = JsonNode.Parse("""["Atlantis"]"""));
        world.To(End);

        Assert.That(Winners(await world.Draw(id)), Is.EqualTo(Of(923012)));
        foreach (var (method, path) in new (HttpMethod, string)[]
        {
            (HttpMethod.Get, $"{Admins}/{id}/run"), (HttpMethod.Post, $"{Admins}/{id}/state"), (HttpMethod.Post, $"{Admins}/{id}/test-entries/clear"),
            (HttpMethod.Post, $"{Admins}/{id}/draw"), (HttpMethod.Put, $"{Admins}/{id}/left-out/923010"),
        })
        {
            var refused = await world.Send(method, path, method == HttpMethod.Get ? null : new JsonObject(), Member);
            Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{method} {path}: {refused.Body}");
            Assert.That((await world.Send(method, path, caller: null)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), path);
        }
    }

    // ---------------------------------------------------------------- TC-LINK-01

    [Test]
    public async Task Linking_an_extra_student_moves_their_entries_winners_and_left_out_rows()
    {
        var id = await EnteredAsync(3, 1);
        var second = await world.CreateLiveAsync();
        await world.Score(second, 923010, 2);
        world.To(End);
        await world.Draw(id);
        await world.LeaveOut(id, 923010, false);
        await world.LeaveOut(id, 923011, true);
        var third = await world.CreateAsync();
        await TestDatabase.ExecuteAsync(
            "insert into assessment.competition_invited (competition_id, token, invited_at, invited_by) values "
            + $"({id}, 923010, now(), {Admin}), ({id}, 923011, now(), {Admin}), ({third}, 923010, now(), {Admin})");

        await using (var source = Npgsql.NpgsqlDataSource.Create(TestDatabase.AppConnection))
        {
            await using var tx = await source.BeginAsync(CancellationToken.None);
            await Tsr.Assessment.Api.AssessmentCommands.MoveQuizRecordsAsync(tx, 923010, 923011, [], [], CancellationToken.None);
            await tx.CommitAsync(CancellationToken.None);
        }

        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries", "token = 923010"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries", "token = 923011"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_entries", "token = 923011 and correct = 1"), Is.EqualTo(1), "the kept number's entry stays");
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_winners", "token = 923011"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_left_out", "token = 923011 and left_out"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_left_out", "token = 923010"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_invited", "token = 923011"), Is.EqualTo(2), "invitations follow the kept number");
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_invited", "token = 923010"), Is.Zero);
    }
}
