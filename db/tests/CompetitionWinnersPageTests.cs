using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.CompetitionWorld;

namespace Tsr.Db.Tests;

/// <summary>Publishing winners and the public winners page (capabilities/quiz-competition.md, R21, R23, M15, M16).</summary>
[TestFixture]
public sealed class CompetitionWinnersPageTests
{
    private const string AfterGrand = "2027-01-02T23:00:00+05:30";
    private const string NothingNew = "There are no new winners to publish.";

    private CompetitionWorld world = null!;

    [SetUp]
    public async Task StartAsync() => world = await CompetitionWorld.StartAsync();

    [TearDown]
    public async Task StopAsync()
    {
        world.Dispose();
        await ClearAsync();
    }

    private static string Text(JsonNode node, string name) => node[name]!.GetValue<string>();

    private static int Number(JsonNode node, string name) => node[name]!.GetValue<int>();

    private Task<JsonNode> Page(int id, int? caller = null) => world.Ok(HttpMethod.Get, $"/competitions/{id}/winners", caller: caller);

    private Task<JsonNode> Home(int? caller = null) => world.Ok(HttpMethod.Get, "/quiz/info", caller: caller);

    private Task<MembershipTestKit.Reply> TryPublish(int id, int? caller = Admin, int seen = 0) =>
        world.Send(HttpMethod.Post, $"{Admins}/{id}/publish", new JsonObject { ["latest_winner"] = seen }, caller);

    private async Task<int> SeenAsync(int id) => Number(await world.Run(id), "latest_winner");

    private async Task<JsonNode> Publish(int id) =>
        await world.Ok(HttpMethod.Post, $"{Admins}/{id}/publish", new JsonObject { ["latest_winner"] = await SeenAsync(id) });

    private static string[] Names(JsonNode winners) => [.. winners.AsArray().Select(w => Text(w!, "name"))];

    private static string[] PrizeNames(JsonNode page) => [.. page["prizes"]!.AsArray().SelectMany(p => Names(p!["winners"]!))];

    private static (int Number, string[] Names)[] Episodes(JsonNode page) =>
        [.. page["episodes"]!.AsArray().Select(e => (Number(e!, "number"), Names(e!["winners"]!)))];

    private static string Named(int token) => "Quiz " + token;

    private static async Task<int[]> MembersAsync(int count)
    {
        int[] tokens = [.. Enumerable.Range(923010, count)];
        foreach (var token in tokens)
        {
            await AddAsync(token);
        }

        return tokens;
    }

    /// <summary>A live Grand quiz that has ended, three members passed it and its winners are drawn.</summary>
    private async Task<int> DrawnGrandAsync()
    {
        var members = await MembersAsync(3);
        var id = await world.CreateLiveAsync();
        world.To(Start);
        foreach (var member in members)
        {
            await world.Score(id, member, 3);
        }

        world.To(AfterGrand);
        await world.Draw(id);
        return id;
    }

    [Test]
    public async Task Winners_are_shown_to_everyone_with_prize_name_and_city_only_once_published()
    {
        var id = await DrawnGrandAsync();
        Assert.That(Number(await world.Run(id), "unpublished"), Is.EqualTo(3));
        Assert.That((await Page(id))["prizes"]!.AsArray(), Is.Empty);
        Assert.That((await Home())["winners_url"], Is.Null);
        Assert.That(Text(await Home(), "message"), Is.EqualTo("The quiz has ended. Winners will be announced on our YouTube channel."));
        Assert.That((await world.Ok(HttpMethod.Get, $"/competitions/{id}", caller: 923010))["winners_published"]!.GetValue<bool>(), Is.False);

        var run = await Publish(id);

        Assert.That(Number(run, "unpublished"), Is.Zero);
        var page = await Page(id);
        Assert.That((Text(page, "title"), Text(page, "kind"), page["mega_winner"], page["student_winner"]), Is.EqualTo(("Synthetic Grand Quiz", "grand", (JsonNode?)null, (JsonNode?)null)));
        Assert.That(page["prizes"]!.AsArray().Select(p => (Text(p!, "label"), p!["winners"]!.AsArray().Count)), Is.EqualTo(((string, int)[])[("First", 1), ("Second", 2)]));
        Assert.That(PrizeNames(page), Is.EquivalentTo((string[])[Named(923010), Named(923011), Named(923012)]));
        var winner = page["prizes"]![0]!["winners"]![0]!.AsObject();
        Assert.That(winner.Select(f => f.Key), Is.EqualTo((string[])["name", "city"]), "never a member number");
        Assert.That(winner["city"]!.GetValue<string>(), Does.StartWith("Mumbai"));
        Assert.That(page.ToJsonString(), Does.Not.Contain("token"));
        Assert.That(Text(await Home(), "winners_url"), Is.EqualTo($"https://app.example.invalid/quiz/{id}/winners"));
        Assert.That(Text(await Home(), "message"), Is.EqualTo("The quiz has ended. See the winners on app.example.invalid."));
        Assert.That((await world.Ok(HttpMethod.Get, $"/competitions/{id}", caller: 923010))["winners_published"]!.GetValue<bool>(), Is.True);
        Assert.That((await world.Look(id, 923010))["winners_published"]!.GetValue<bool>(), Is.True);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "payload->>'action' = 'winners_published'"), Is.EqualTo(1));
    }

    [Test]
    public async Task Winners_drawn_again_replace_those_on_the_page_at_the_next_publish()
    {
        var id = await DrawnGrandAsync();
        await Publish(id);
        Assert.That((await TryPublish(id, seen: await SeenAsync(id))).Detail, Is.EqualTo(NothingNew));

        await world.Draw(id, again: true);

        Assert.That((await Page(id))["prizes"]!.AsArray(), Is.Empty, "the replaced winners leave the page, the new ones wait");
        await Publish(id);
        Assert.That(PrizeNames(await Page(id)), Has.Length.EqualTo(3));
        var again = await TryPublish(id, seen: await SeenAsync(id));
        Assert.That((again.Status, again.Detail), Is.EqualTo((HttpStatusCode.Conflict, NothingNew)));
    }

    [Test]
    public async Task Winners_drawn_again_by_someone_else_are_not_published_unseen()
    {
        var id = await DrawnGrandAsync();
        var seen = await SeenAsync(id);
        await world.Draw(id, again: true);

        var refused = await TryPublish(id, seen: seen);

        Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.Conflict, "The winners were drawn again. Refresh, check them, and publish then.")));
        Assert.That((await Page(id))["prizes"]!.AsArray(), Is.Empty);
        Assert.That((await world.Send(HttpMethod.Post, $"{Admins}/{id}/publish", new JsonObject())).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    [Test]
    public async Task Winners_keep_the_prize_they_were_drawn_for_when_the_prizes_are_edited()
    {
        var id = await DrawnGrandAsync();
        await Publish(id);
        var before = (await Page(id))["prizes"]!.ToJsonString();

        await world.Save(id, body => body["prizes"] = JsonNode.Parse("""[{"label":"Second","winners":2}]"""));

        Assert.That((await Page(id))["prizes"]!.ToJsonString(), Is.EqualTo(before));
        var checkedByAdmin = (await world.Run(id))["prizes"]!.AsArray().Select(p => (Text(p!, "label"), string.Join(',', Names(p!["winners"]!))));
        var published = (await Page(id))["prizes"]!.AsArray().Select(p => (Text(p!, "label"), string.Join(',', Names(p!["winners"]!))));
        Assert.That(checkedByAdmin, Is.EqualTo(published), "the admin checks what the public sees");
    }

    [Test]
    public async Task A_winner_kept_without_a_prize_name_is_shown_under_the_quizs_own()
    {
        var id = await DrawnGrandAsync();
        await Publish(id);

        // What the image before the column stores while a release is rolled out.
        await TestDatabase.ExecuteAsync("update assessment.competition_winners set prize_label = ''");

        Assert.That((await Page(id))["prizes"]!.AsArray().Select(p => Text(p!, "label")), Is.EqualTo((string[])["First", "Second"]));
    }

    [Test]
    public async Task Publishing_needs_the_quiz_admin_right()
    {
        var id = await DrawnGrandAsync();

        Assert.That((await TryPublish(id, Member)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await TryPublish(id, null)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await TryPublish(id + 1)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Page(id))["prizes"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task A_quiz_in_testing_shows_its_winners_to_quiz_admins_only_and_clearing_removes_them()
    {
        var members = await MembersAsync(3);
        foreach (var member in members)
        {
            await TestDatabase.ExecuteAsync($"insert into access.user_permissions (user_id, permission) select id, 'quiz:admin:all' from identity.users where token = {member}");
        }

        var id = await world.CreateAsync();
        world.To(Start);
        foreach (var member in members)
        {
            await world.Score(id, member, 3);
        }

        world.To(AfterGrand);
        await world.Draw(id);
        await Publish(id);

        Assert.That(PrizeNames(await Page(id, Admin)), Has.Length.EqualTo(3));
        foreach (var caller in (int?[])[Member, null])
        {
            Assert.That((await world.Send(HttpMethod.Get, $"/competitions/{id}/winners", caller: caller)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        }

        await world.Ok(HttpMethod.Post, $"{Admins}/{id}/test-entries/clear", caller: Resetter);
        Assert.That((await Page(id, Admin))["prizes"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task A_winner_whose_account_was_deleted_is_left_out()
    {
        var id = await DrawnGrandAsync();
        await Publish(id);

        // What AssessmentCommands.EraseWinnerDetailsAsync does on a deletion (TestDeletionTests).
        await TestDatabase.ExecuteAsync("update assessment.competition_winners set name = '', city = '' where token = 923011");

        Assert.That(PrizeNames(await Page(id)), Is.EquivalentTo((string[])[Named(923010), Named(923012)]));
    }

    [Test]
    public async Task The_page_stays_after_the_quiz_has_left_home_and_a_newer_quiz_is_live()
    {
        var id = await DrawnGrandAsync();
        await Publish(id);

        world.To("2027-01-06T00:00:00+05:30");
        await world.CreateLiveAsync(body =>
        {
            body["registration_at"] = "2027-01-06T00:00:00+05:30";
            body["episodes"]![0]!["starts_at"] = "2027-01-07T21:00:00+05:30";
            body["ends_at"] = "2027-01-07T22:30:00+05:30";
            body["leaves_home_at"] = "2027-01-09T00:00:00+05:30";
        });

        Assert.That(PrizeNames(await Page(id)), Has.Length.EqualTo(3));
    }

    [Test]
    public async Task A_mega_quizs_episodes_are_added_while_it_runs_and_the_overall_winners_stand_on_their_own()
    {
        var members = await MembersAsync(6);
        var id = await world.CreateLiveMegaAsync();
        world.To(MegaStart(1));
        foreach (var member in members)
        {
            await world.Score(id, member, 3);
        }

        await world.Draw(id, "daily");
        Assert.That(Episodes(await Page(id)), Is.Empty);
        await Publish(id);

        var first = Episodes(await Page(id));
        Assert.That(first.Select(e => (e.Number, e.Names.Length)), Is.EqualTo(((int, int)[])[(1, 1)]), "episode 2 is not drawn and the quiz runs on");

        world.To(MegaStart(2));
        foreach (var member in members)
        {
            await world.Score(id, member, 3, 2);
        }

        await world.Draw(id, "daily");
        Assert.That(Episodes(await Page(id)).Select(e => e.Number), Is.EqualTo(Of(1)));
        await Publish(id);
        var two = Episodes(await Page(id));
        Assert.That(two.Select(e => e.Number), Is.EqualTo(Of(2, 1)), "the latest episode first");

        await world.Draw(id, "daily", again: true);
        Assert.That(Episodes(await Page(id)).Select(e => e.Number), Is.EqualTo(Of(1)), "the replaced name is gone");
        await Publish(id);

        world.To(MegaStart(3));
        foreach (var member in members)
        {
            await world.Score(id, member, 3, 3);
        }

        await world.Draw(id, "daily");
        world.To(MegaEnd);
        await world.Draw(id, "mega");
        Assert.That((await Page(id))["mega_winner"], Is.Null);
        await Publish(id);

        var page = await Page(id);
        Assert.That((page["mega_winner"] is null, page["student_winner"]), Is.EqualTo((false, (JsonNode?)null)));
        Assert.That(Episodes(page).Select(e => e.Number), Is.EqualTo(Of(3, 2, 1)));
        Assert.That(page["prizes"]!.AsArray(), Is.Empty);
    }
}
