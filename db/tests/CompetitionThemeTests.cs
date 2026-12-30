using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The quiz themes (/admin/competition-themes) and picking one for a quiz (POST /admin/competitions/{id}/theme), against a real database through the API as the limited role
/// (capabilities/quiz-competition.md). World: 923001 holds quiz:admin (a named grant), 923004 holds nothing.
/// </summary>
[TestFixture]
public sealed class CompetitionThemeTests
{
    private const int Admin = 923001;
    private const int Nobody = 923004;
    private const string Themes = "/admin/competition-themes";
    private const string Quizzes = "/admin/competitions";
    private const string Empty = "truncate assessment.competitions, assessment.competition_themes restart identity cascade";

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task StartAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate access.user_permissions, platform.outbox, assessment.quiz_state restart identity cascade");
        await TestDatabase.ExecuteAsync(Empty);
        kit = new MembershipTestKit();
        foreach (var token in new[] { Admin, Nobody })
        {
            await MembershipTestKit.AddMemberAsync(token, "Quiz " + token, "1");
        }

        await TestDatabase.ExecuteAsync("insert into access.user_permissions (user_id, permission) select id, 'quiz:admin:all' from identity.users where token = 923001");
    }

    [TearDown]
    public async Task StopAsync()
    {
        kit.Dispose();
        // A live quiz would answer GET /quiz/info in another fixture.
        await TestDatabase.ExecuteAsync(Empty);
    }

    /// <summary>A PNG header of 1600 by 400; <paramref name="mark"/> tells two apart.</summary>
    private static byte[] Png(byte mark) =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x06, 0x40, 0, 0, 0x01, 0x90, 8, 2, 0, 0, 0, 0, 0, 0, 0, mark];

    private async Task<(HttpStatusCode Status, string Body, JsonNode? Json)> Send(HttpMethod method, string path, JsonNode? body = null, int? caller = Admin)
    {
        var reply = caller is { } token ? await kit.SendAsync(token, method, path, body?.ToJsonString()) : await kit.SendUnsignedAsync(method, path, body?.ToJsonString());
        return (reply.Status, reply.Body, reply.Json);
    }

    private async Task<JsonNode> Ok(HttpMethod method, string path, JsonNode? body = null)
    {
        var reply = await Send(method, path, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), $"{method} {path}: {reply.Body}");
        return reply.Json!;
    }

    private async Task<(HttpStatusCode, string)> Refused(HttpMethod method, string path, JsonNode body)
    {
        var reply = await Send(method, path, body);
        return (reply.Status, reply.Body);
    }

    private static JsonObject Theme(string? name, string rules = "", int? version = null) => new() { ["version"] = version, ["name"] = name, ["rules_text"] = rules };

    private static int Number(JsonNode node, string field) => node[field]!.GetValue<int>();

    private static string? Text(JsonNode node, string field) => node[field]?.GetValue<string>();

    private async Task<JsonArray> List() => (await Ok(HttpMethod.Get, Themes))["items"]!.AsArray();

    private async Task<int> NewQuiz() => Number(await Ok(HttpMethod.Post, Quizzes, new JsonObject { ["kind"] = "grand" }), "id");

    private Task<JsonNode> Quiz(int id) => Ok(HttpMethod.Get, $"{Quizzes}/{id}");

    private async Task Upload(string path, byte mark)
    {
        var reply = await kit.SendBytesAsync(Admin, HttpMethod.Put, path, Png(mark));
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), $"{path}: {reply.Text}");
    }

    /// <summary>The mark of the picture served at this address to anyone, or "none".</summary>
    private async Task<string> Mark(string? address)
    {
        if (address is null)
        {
            return "none";
        }

        var served = await kit.SendBytesAsync(null, HttpMethod.Get, address);
        Assert.That(served.Status, Is.EqualTo(HttpStatusCode.OK), address);
        return served.Bytes[^1].ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A theme with rules text "Rules of {name}.", a banner marked <paramref name="mark"/> and, unless left out, a frame marked one more.</summary>
    private async Task<int> NewTheme(string name, byte mark, bool frame = true)
    {
        var id = Number(await Ok(HttpMethod.Post, Themes, Theme(name, $"Rules of {name}.")), "id");
        await Upload($"{Themes}/{id}/pictures/banner", mark);
        if (frame)
        {
            await Upload($"{Themes}/{id}/pictures/frame", (byte)(mark + 1));
        }

        return id;
    }

    private async Task<(HttpStatusCode Status, string Body, JsonNode? Json)> Pick(int quiz, int? theme, bool replace = false, int? version = null) =>
        await Send(
            HttpMethod.Post,
            $"{Quizzes}/{quiz}/theme",
            new JsonObject { ["version"] = version ?? Number(await Quiz(quiz), "version"), ["theme_id"] = theme, ["replace"] = replace });

    private async Task<JsonNode> Picked(int quiz, int? theme, bool replace = false)
    {
        var reply = await Pick(quiz, theme, replace);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    /// <summary>A quiz's name, rules text and the marks of its banner and frame.</summary>
    private async Task<(string?, string?, string, string)> Look(int quiz)
    {
        var read = await Quiz(quiz);
        return (Text(read, "series"), Text(read, "rules_text"), await Mark(Text(read, "banner_url")), await Mark(Text(read, "winners_frame_url")));
    }

    // ---------------------------------------------------------------- T1

    [Test]
    public async Task A_theme_is_added_changed_and_removed_and_the_list_is_by_name()
    {
        var second = await Ok(HttpMethod.Post, Themes, Theme("Shahzadi-e-Kaunain", "Second."));
        var first = await Ok(HttpMethod.Post, Themes, Theme("  Kull-e-Iman  ", "First."));
        Assert.That((Text(first, "name"), Text(first, "rules_text"), Number(first, "version")), Is.EqualTo(("Kull-e-Iman", "First.", 1)));
        Assert.That((first["banner_url"], first["frame_url"]), Is.EqualTo(((JsonNode?)null, (JsonNode?)null)));
        Assert.That((await List()).Select(t => Text(t!, "name")), Is.EqualTo((List<string>)["Kull-e-Iman", "Shahzadi-e-Kaunain"]));

        var changed = await Ok(HttpMethod.Put, $"{Themes}/{Number(first, "id")}", Theme("Panah-e-Kayenaat", "Changed.", 1));

        Assert.That((Text(changed, "name"), Text(changed, "rules_text"), Number(changed, "version")), Is.EqualTo(("Panah-e-Kayenaat", "Changed.", 2)));
        var left = await Ok(HttpMethod.Delete, $"{Themes}/{Number(second, "id")}");
        Assert.That(left["items"]!.AsArray().Select(t => Text(t!, "name")), Is.EqualTo((List<string>)["Panah-e-Kayenaat"]));
        Assert.That((await Send(HttpMethod.Delete, $"{Themes}/{Number(second, "id")}")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Send(HttpMethod.Put, $"{Themes}/999", Theme("X", "", 1))).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_name_in_use_a_wrong_text_and_an_old_version_are_refused()
    {
        var id = Number(await Ok(HttpMethod.Post, Themes, Theme("Kull-e-Iman")), "id");
        await Ok(HttpMethod.Post, Themes, Theme("Panah-e-Kayenaat"));
        const string InUse = """{"detail":"A theme already has this name."}""";

        Assert.That(await Refused(HttpMethod.Post, Themes, Theme("kull-e-iman")), Is.EqualTo((HttpStatusCode.Conflict, InUse)));
        Assert.That(await Refused(HttpMethod.Put, $"{Themes}/{id}", Theme("Panah-e-Kayenaat", "", 1)), Is.EqualTo((HttpStatusCode.Conflict, InUse)));
        Assert.That(
            await Refused(HttpMethod.Post, Themes, Theme("  ")), Is.EqualTo((HttpStatusCode.UnprocessableEntity, """{"detail":"Give the theme a name."}""")));
        Assert.That(
            await Refused(HttpMethod.Post, Themes, Theme(new string('a', 101))),
            Is.EqualTo((HttpStatusCode.UnprocessableEntity, """{"detail":"The theme name can be at most 100 characters."}""")));
        Assert.That(
            await Refused(HttpMethod.Post, Themes, Theme("Long", new string('a', 5001))),
            Is.EqualTo((HttpStatusCode.UnprocessableEntity, """{"detail":"The theme\u0027s rules text can be at most 5000 characters."}""")));
        await Ok(HttpMethod.Put, $"{Themes}/{id}", Theme("Kull-e-Iman", "Newer.", 1));
        Assert.That(
            await Refused(HttpMethod.Put, $"{Themes}/{id}", Theme("Kull-e-Iman", "Older.", 1)),
            Is.EqualTo((HttpStatusCode.Conflict, """{"detail":"Someone else saved this theme. Open it again and make your change there."}""")));
        Assert.That((await List()).Select(t => Text(t!, "rules_text")), Is.EqualTo((List<string>)["Newer.", ""]));
    }

    [Test]
    public async Task There_are_at_most_100_themes()
    {
        await TestDatabase.ExecuteAsync(
            "insert into assessment.competition_themes (name, rules_text, version, updated_at, updated_by) select 'Theme ' || n, '', 1, now(), 923001 from generate_series(1, 99) n");
        await Ok(HttpMethod.Post, Themes, Theme("The hundredth"));

        Assert.That(
            await Refused(HttpMethod.Post, Themes, Theme("One more")),
            Is.EqualTo((HttpStatusCode.UnprocessableEntity, """{"detail":"There can be at most 100 themes. Remove one first."}""")));
        Assert.That(await List(), Has.Count.EqualTo(100));
    }

    [Test]
    public async Task Without_quiz_admin_every_theme_route_is_403_before_any_read_and_signed_out_is_401()
    {
        (HttpMethod Method, string Path)[] routes =
        [
            (HttpMethod.Get, Themes),
            (HttpMethod.Post, Themes),
            (HttpMethod.Put, $"{Themes}/999"),
            (HttpMethod.Delete, $"{Themes}/999"),
            (HttpMethod.Put, $"{Themes}/999/pictures/banner"),
            (HttpMethod.Delete, $"{Themes}/999/pictures/frame"),
            (HttpMethod.Post, $"{Quizzes}/999/theme"),
        ];

        foreach (var (method, path) in routes)
        {
            Assert.That((await Send(method, path, caller: Nobody)).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{method} {path}");
            Assert.That((await Send(method, path, caller: null)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}");
        }
    }

    // ---------------------------------------------------------------- T2

    [Test]
    public async Task Picking_a_theme_gives_the_quiz_its_name_rules_text_and_pictures_at_the_quizs_own_addresses()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        var quiz = await NewQuiz();

        var picked = await Picked(quiz, theme);

        Assert.That(Number(picked, "version"), Is.EqualTo(2));
        Assert.That(await Look(quiz), Is.EqualTo(("Kull-e-Iman", "Rules of Kull-e-Iman.", "10", "11")));
        Assert.That(Text(picked, "banner_url"), Does.StartWith($"/competitions/{quiz}/pictures/banner/"));
        Assert.That(Text(picked, "winners_frame_url"), Does.StartWith($"/competitions/{quiz}/pictures/frame/"));
    }

    [Test]
    public async Task The_themes_name_is_the_series_the_home_screen_is_told()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        using var world = await CompetitionWorld.StartAsync();
        var quiz = await world.CreateAsync();
        var version = Number(await world.Read(quiz), "version");
        await world.Ok(HttpMethod.Post, $"{Quizzes}/{quiz}/theme", new JsonObject { ["version"] = version, ["theme_id"] = theme, ["replace"] = false });
        Assert.That((await world.SetState(quiz, "live")).Status, Is.EqualTo(HttpStatusCode.OK));
        world.To(CompetitionWorld.Start);

        var info = await world.Ok(HttpMethod.Get, "/quiz/info", caller: null);

        Assert.That(Text(info, "series"), Is.EqualTo("Kull-e-Iman"), info.ToJsonString());
    }

    // ---------------------------------------------------------------- T3

    [TestCase("banner")]
    [TestCase("frame")]
    [TestCase("rules")]
    public async Task A_quiz_with_a_banner_a_frame_or_rules_text_is_left_as_it_is_until_replace_is_said(string has)
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10, frame: false);
        var quiz = await NewQuiz();
        if (has == "rules")
        {
            await TestDatabase.ExecuteAsync($"update assessment.competitions set rules_text = 'Ours.' where id = {quiz}");
        }
        else
        {
            await Upload($"{Quizzes}/{quiz}/pictures/{has}", 90);
        }

        var before = (await Quiz(quiz)).ToJsonString();

        var refused = await Pick(quiz, theme);

        Assert.That(
            (refused.Status, refused.Body),
            Is.EqualTo((HttpStatusCode.Conflict, """{"detail":"This quiz already has a banner, winners frame or rules text. Confirm that they are replaced."}""")));
        Assert.That((await Quiz(quiz)).ToJsonString(), Is.EqualTo(before));

        await Picked(quiz, theme, replace: true);

        Assert.That(await Look(quiz), Is.EqualTo(("Kull-e-Iman", "Rules of Kull-e-Iman.", "10", "none")), "a theme without a frame empties the frame");
    }

    [Test]
    public async Task A_pick_at_an_old_version_or_of_an_unknown_theme_changes_nothing()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        var quiz = await NewQuiz();

        Assert.That((await Pick(quiz, theme, version: 7)).Status, Is.EqualTo(HttpStatusCode.Conflict));
        var unknown = await Pick(quiz, 999);
        Assert.That((unknown.Status, unknown.Body), Is.EqualTo((HttpStatusCode.NotFound, """{"detail":"Theme not found"}""")));
        Assert.That((await Send(HttpMethod.Post, $"{Quizzes}/999/theme", new JsonObject { ["version"] = 1, ["theme_id"] = theme })).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Send(HttpMethod.Post, $"{Quizzes}/{quiz}/theme", new JsonObject { ["theme_id"] = theme })).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(Number(await Quiz(quiz), "version"), Is.EqualTo(1));
    }

    // ---------------------------------------------------------------- T4, T5

    [Test]
    public async Task A_quizs_own_changes_leave_the_theme_and_other_quizzes()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        var one = await NewQuiz();
        var two = await NewQuiz();
        await Picked(one, theme);
        await Picked(two, theme);

        await Upload($"{Quizzes}/{one}/pictures/banner", 90);
        await kit.SendBytesAsync(Admin, HttpMethod.Delete, $"{Quizzes}/{one}/pictures/frame");
        await TestDatabase.ExecuteAsync($"update assessment.competitions set rules_text = 'Ours.' where id = {one}");

        Assert.That(await Look(one), Is.EqualTo(("Kull-e-Iman", "Ours.", "90", "none")));
        Assert.That(await Look(two), Is.EqualTo(("Kull-e-Iman", "Rules of Kull-e-Iman.", "10", "11")));
        var kept = (await List())[0]!;
        Assert.That((Text(kept, "rules_text"), await Mark(Text(kept, "banner_url")), await Mark(Text(kept, "frame_url"))), Is.EqualTo(("Rules of Kull-e-Iman.", "10", "11")));
    }

    [Test]
    public async Task A_theme_changed_and_then_removed_leaves_the_quizzes_that_used_it_until_it_is_picked_again()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        var quiz = await NewQuiz();
        await Picked(quiz, theme);

        await Ok(HttpMethod.Put, $"{Themes}/{theme}", Theme("Panah-e-Kayenaat", "New rules.", 1));
        await Upload($"{Themes}/{theme}/pictures/banner", 20);
        await kit.SendBytesAsync(Admin, HttpMethod.Delete, $"{Themes}/{theme}/pictures/frame");

        Assert.That(await Look(quiz), Is.EqualTo(("Kull-e-Iman", "Rules of Kull-e-Iman.", "10", "11")));
        await Picked(quiz, theme, replace: true);
        Assert.That(await Look(quiz), Is.EqualTo(("Panah-e-Kayenaat", "New rules.", "20", "none")));

        await Ok(HttpMethod.Delete, $"{Themes}/{theme}");

        Assert.That(await Look(quiz), Is.EqualTo(("Panah-e-Kayenaat", "New rules.", "20", "none")));
    }

    // ---------------------------------------------------------------- T6

    [Test]
    public async Task No_theme_empties_only_the_name()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        var quiz = await NewQuiz();
        await Picked(quiz, theme);

        await Picked(quiz, null);

        Assert.That(await Look(quiz), Is.EqualTo(("", "Rules of Kull-e-Iman.", "10", "11")));
    }

    [Test]
    public async Task A_copy_takes_the_name_the_rules_text_and_both_pictures()
    {
        var theme = await NewTheme("Kull-e-Iman", mark: 10);
        var quiz = await NewQuiz();
        await Picked(quiz, theme);

        var copy = Number(await Ok(HttpMethod.Post, $"{Quizzes}/{quiz}/copy", new JsonObject()), "id");

        Assert.That(await Look(copy), Is.EqualTo(("Kull-e-Iman", "Rules of Kull-e-Iman.", "10", "11")));
    }
}
