using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Preparing a quiz of our own (/admin/competitions) against a real database through the API as the limited role (capabilities/quiz-competition.md).
/// World: 923001 and 923002 hold quiz:admin (named grants), 923004 holds nothing.
/// </summary>
[TestFixture]
public sealed class CompetitionTests
{
    private const int Admin = 923001;
    private const int OtherAdmin = 923002;
    private const int Nobody = 923004;
    private const string Route = "/admin/competitions";

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task StartAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate access.user_permissions, platform.outbox, assessment.quiz_state, assessment.competitions, platform.geo_countries restart identity cascade");
        kit = new MembershipTestKit();
        foreach (var token in new[] { Admin, OtherAdmin, Nobody })
        {
            await MembershipTestKit.AddMemberAsync(token, "Quiz " + token, "1");
        }

        await TestDatabase.ExecuteAsync(
            "insert into access.user_permissions (user_id, permission) select id, 'quiz:admin:all' from identity.users where token in (923001, 923002)");
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    private Task<MembershipTestKit.Reply> Send(HttpMethod method, string path, JsonNode? body = null, int caller = Admin) =>
        kit.SendAsync(caller, method, path, body?.ToJsonString());

    private async Task<JsonNode> Ok(HttpMethod method, string path, JsonNode? body = null)
    {
        var reply = await Send(method, path, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private Task<JsonNode> Create(string kind) => Ok(HttpMethod.Post, Route, new JsonObject { ["kind"] = kind });

    private Task<JsonNode> Read(JsonNode quiz) => Ok(HttpMethod.Get, $"{Route}/{Id(quiz)}");

    private static int Id(JsonNode quiz) => quiz["id"]!.GetValue<int>();

    private static int Version(JsonNode quiz) => quiz["version"]!.GetValue<int>();

    private static string Text(JsonNode quiz, string field) => quiz[field]!.ToJsonString();

    /// <summary>The body a save of <paramref name="quiz"/> as read sends, changed by <paramref name="change"/>.</summary>
    private static JsonObject Saving(JsonNode quiz, Action<JsonObject>? change = null)
    {
        var body = (JsonObject)quiz.DeepClone();
        foreach (var field in new[] { "id", "kind", "state", "missing", "banner_url" })
        {
            body.Remove(field);
        }

        change?.Invoke(body);
        return body;
    }

    private Task<MembershipTestKit.Reply> Put(JsonNode quiz, Action<JsonObject>? change = null, int caller = Admin) =>
        Send(HttpMethod.Put, $"{Route}/{Id(quiz)}", Saving(quiz, change), caller);

    private async Task<JsonNode> Save(JsonNode quiz, Action<JsonObject>? change = null)
    {
        var reply = await Put(quiz, change);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private static JsonArray Episodes(params string?[] starts) =>
        new([.. starts.Select(s => (JsonNode)new JsonObject { ["starts_at"] = s })]);

    private static void Fill(JsonObject body)
    {
        body["title"] = "Synthetic quiz";
        body["series"] = "Series 1";
        body["winners_frame_url"] = "https://example.invalid/frame.png";
        body["registration_at"] = "2027-01-01T09:00:00+05:30";
        body["ends_at"] = "2027-01-20T22:00:00+05:30";
        body["leaves_home_at"] = "2027-01-25T00:00:00+05:30";
        body["passing_percent"] = 80;
        body["prizes"] = JsonNode.Parse("""[{"label":"First","winners":1},{"label":"Second","winners":12}]""");
        body["excluded_countries"] = JsonNode.Parse("""["Atlantis","Lemuria"]""");
    }

    /// <summary><see cref="Fill"/> for a Mega quiz, which has one list of daily winners.</summary>
    private static void FillMega(JsonObject body)
    {
        Fill(body);
        body["prizes"] = JsonNode.Parse("""[{"label":"Daily","winners":3}]""");
    }

    private static JsonObject Question(string text, int options, int correct) => new()
    {
        ["text"] = text,
        ["options"] = new JsonArray([.. Enumerable.Range(1, options).Select(n => (JsonNode)JsonValue.Create($"{text} option {n}")!)]),
        ["correct_option"] = correct,
    };

    private Task<MembershipTestKit.Reply> PutQuestions(int id, int number, int version, params JsonObject[] questions) =>
        Send(HttpMethod.Put, $"{Route}/{id}/episodes/{number}/questions", new JsonObject
        {
            ["version"] = version,
            ["questions"] = new JsonArray([.. questions.Select(q => q.DeepClone())]),
        });

    private async Task<JsonNode> SaveQuestions(int id, int number, int version, params JsonObject[] questions)
    {
        var reply = await PutQuestions(id, number, version, questions);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private Task<JsonNode> Questions(int id, int number) => Ok(HttpMethod.Get, $"{Route}/{id}/episodes/{number}/questions");

    // ---------------------------------------------------------------- TC-R1-01, TC-R3-01, TC-G2

    [Test]
    public async Task A_new_quiz_has_one_episode_no_look_of_its_own_a_passing_score_of_100_and_names_what_it_lacks()
    {
        var grand = await Create("grand");

        Assert.That((grand["kind"]!.GetValue<string>(), grand["state"]!.GetValue<string>(), Version(grand), grand["passing_percent"]!.GetValue<int>()), Is.EqualTo(("grand", "testing", 1, 100)));
        Assert.That(((JsonObject)grand).ContainsKey("colors"), Is.False, "one fixed look: no colour is a setting");
        Assert.That(grand["minimum_episodes"], Is.Null);
        Assert.That(grand["episodes"]!.AsArray().Select(e => e!["number"]!.GetValue<int>()), Is.EqualTo((List<int>)[1]));
        Assert.That(grand["missing"]!.AsArray(), Has.Count.EqualTo(5));
        Assert.That((await Send(HttpMethod.Post, Route, new JsonObject { ["kind"] = "regional" })).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    [TestCase("grand")]
    [TestCase("mega")]
    public async Task Every_setting_of_a_quiz_is_read_back_as_saved(string kind)
    {
        var quiz = await Create(kind);
        Action<JsonObject> fill = kind == "mega" ? FillMega : Fill;

        var saved = await Save(quiz, body =>
        {
            fill(body);
            body["episodes"]![0]!["starts_at"] = "2027-01-02T21:00:00+05:30";
        });
        var read = await Read(quiz);

        Assert.That(read.ToJsonString(), Is.EqualTo(saved.ToJsonString()));
        Assert.That(Version(read), Is.EqualTo(2));
        foreach (var field in new[] { "title", "series", "winners_frame_url", "registration_at", "ends_at", "leaves_home_at", "passing_percent", "prizes", "excluded_countries" })
        {
            var sent = Saving(quiz, fill);
            Assert.That(Text(read, field).Replace("\\u002B", "+", StringComparison.Ordinal), Is.EqualTo(Text(sent, field).Replace("\\u002B", "+", StringComparison.Ordinal)), field);
        }
    }

    [Test]
    public async Task An_excluded_country_that_is_not_in_the_country_list_is_422_and_nothing_changes()
    {
        await TestDatabase.ExecuteAsync("insert into platform.geo_countries (code, name, has_postal_codes) values ('CU', 'Cuba', false), ('CH', 'Switzerland', false)");
        try
        {
            var quiz = await Create("grand");

            var refused = await Put(quiz, body => body["excluded_countries"] = JsonNode.Parse("""["Cuba","Switzerlnd"]"""));

            Assert.That((refused.Status, refused.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "Excluded countries: \"Switzerlnd\" is not in the country list. Check its spelling.")));
            Assert.That(Version(await Read(quiz)), Is.EqualTo(1));
            var saved = await Save(quiz, body => body["excluded_countries"] = JsonNode.Parse("""[" cuba ","SWITZERLAND"]"""));
            Assert.That(saved["excluded_countries"]!.ToJsonString(), Is.EqualTo("""["Cuba","Switzerland"]"""));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("delete from platform.geo_countries");
        }
    }

    [Test]
    public async Task An_excluded_country_typed_without_its_accents_is_saved_as_the_country_list_spells_it()
    {
        await TestDatabase.ExecuteAsync("insert into platform.geo_countries (code, name, has_postal_codes) values ('CW', 'Curaçao', false)");
        try
        {
            var quiz = await Create("grand");

            var saved = await Save(quiz, body => body["excluded_countries"] = JsonNode.Parse("""["curacao"]"""));

            Assert.That(saved["excluded_countries"]![0]!.GetValue<string>(), Is.EqualTo("Curaçao"));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("delete from platform.geo_countries");
        }
    }

    [Test]
    public async Task A_value_outside_its_limit_is_422_and_nothing_changes()
    {
        var quiz = await Create("grand");

        var reply = await Put(quiz, body => body["passing_percent"] = 101);

        Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "The passing score must be between 1 and 100.")));
        Assert.That(Version(await Read(quiz)), Is.EqualTo(1));
        Assert.That((await Put(quiz, body => body.Remove("version"))).Detail, Is.EqualTo("version is required"));
    }

    // ---------------------------------------------------------------- TC-R2-01

    [Test]
    public async Task Questions_with_2_and_6_options_come_back_in_order_with_their_correct_option()
    {
        var quiz = await Create("grand");

        var saved = await SaveQuestions(Id(quiz), 1, 1, Question("First?", 2, 2), Question("Second?", 6, 5));
        var read = await Questions(Id(quiz), 1);

        Assert.That(read.ToJsonString(), Is.EqualTo(saved.ToJsonString()));
        Assert.That(read["questions"]!.AsArray().Select(q => (q!["text"]!.GetValue<string>(), q["options"]!.AsArray().Count, q["correct_option"]!.GetValue<int>())), Is.EqualTo((List<(string, int, int)>)[("First?", 2, 2), ("Second?", 6, 5)]));
        Assert.That((Version(read), read["number"]!.GetValue<int>()), Is.EqualTo((2, 1)));
        Assert.That((await Read(quiz))["episodes"]![0]!["question_count"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That((await Read(quiz)).ToJsonString(), Does.Not.Contain("correct_option"), "only the questions route sends the answers");

        await SaveQuestions(Id(quiz), 1, 2, Question("Only?", 2, 1));
        Assert.That((await Questions(Id(quiz), 1))["questions"]!.AsArray(), Has.Count.EqualTo(1), "a save replaces them all");
        Assert.That((await Send(HttpMethod.Get, $"{Route}/{Id(quiz)}/episodes/2/questions")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await PutQuestions(Id(quiz), 2, 3)).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task No_question_or_answer_reaches_an_event()
    {
        var quiz = await Create("grand");
        await SaveQuestions(Id(quiz), 1, 1, Question("Secret?", 2, 2));

        var events = await TestDatabase.RowAsync(
            "select string_agg(payload::text, ';' order by created_at) as p from platform.outbox where event_type = 'assessment.competition_changed'");

        Assert.That(events!["p"], Does.Contain("\"action\": \"questions_saved\"").And.Contain("\"competitionId\": " + Id(quiz)));
        Assert.That(events["p"], Does.Not.Contain("Secret").And.Not.Contain("correct"));
    }

    // ---------------------------------------------------------------- TC-R4-01, TC-R23-01

    [Test]
    public async Task A_copy_has_the_settings_and_no_dates_or_questions_and_leaves_the_original_alone()
    {
        var quiz = await Create("mega");
        var saved = await Save(quiz, body =>
        {
            FillMega(body);
            body["episodes"] = Episodes("2027-01-02T21:00:00+05:30", "2027-01-03T21:00:00+05:30");
            body["minimum_episodes"] = 1;
        });
        await SaveQuestions(Id(quiz), 1, Version(saved), Question("First?", 2, 1));
        var before = (await Read(quiz)).ToJsonString();

        var copy = await Ok(HttpMethod.Post, $"{Route}/{Id(quiz)}/copy");

        Assert.That(Id(copy), Is.Not.EqualTo(Id(quiz)));
        foreach (var field in new[] { "kind", "title", "series", "winners_frame_url", "passing_percent", "prizes", "excluded_countries", "minimum_episodes" })
        {
            Assert.That(Text(copy, field), Is.EqualTo(Text(saved, field)), field);
        }

        Assert.That((copy["registration_at"], copy["ends_at"], copy["leaves_home_at"], Version(copy)), Is.EqualTo(((JsonNode?)null, (JsonNode?)null, (JsonNode?)null, 1)));
        Assert.That(copy["episodes"]!.AsArray().Select(e => (e!["starts_at"], e["question_count"]!.GetValue<int>())), Is.EqualTo((List<(JsonNode?, int)>)[(null, 0), (null, 0)]));

        await Save(copy, body => body["title"] = "The next one");
        await SaveQuestions(Id(copy), 1, 2, Question("Other?", 2, 2));
        Assert.That((await Read(quiz)).ToJsonString(), Is.EqualTo(before), "a new quiz changes no other");
        Assert.That((await Questions(Id(quiz), 1))["questions"]![0]!["text"]!.GetValue<string>(), Is.EqualTo("First?"));
    }

    // ---------------------------------------------------------------- TC-R5-01, TC-R24-01

    [Test]
    public async Task Without_quiz_admin_every_route_is_403_before_any_read_and_signed_out_is_401()
    {
        (HttpMethod Method, string Path)[] routes =
        [
            (HttpMethod.Get, Route), (HttpMethod.Post, Route), (HttpMethod.Get, Route + "/999"), (HttpMethod.Put, Route + "/999"),
            (HttpMethod.Post, Route + "/999/copy"), (HttpMethod.Get, Route + "/999/episodes/1/questions"), (HttpMethod.Put, Route + "/999/episodes/1/questions"),
        ];

        foreach (var (method, path) in routes)
        {
            var refused = await Send(method, path, method == HttpMethod.Get ? null : new JsonObject(), Nobody);
            Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{method} {path}: {refused.Body}");
            Assert.That((await kit.SendUnsignedAsync(method, path)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}");
        }

        Assert.That(await MembershipTestKit.CountAsync("assessment.competitions"), Is.Zero);
    }

    [Test]
    public async Task Preparing_a_quiz_of_our_own_leaves_the_google_quiz_alone()
    {
        var quiz = await Create("grand");
        await Save(quiz, Fill);
        await SaveQuestions(Id(quiz), 1, 2, Question("First?", 2, 1));

        Assert.That(await MembershipTestKit.CountAsync("assessment.quiz_state"), Is.Zero);
    }

    // ---------------------------------------------------------------- TC-R6-01

    [Test]
    public async Task A_changed_end_is_what_every_read_shows()
    {
        var quiz = await Create("grand");
        var first = await Save(quiz, Fill);

        await Save(first, body => body["ends_at"] = "2027-01-21T10:30:00+05:30");

        Assert.That((await Read(quiz))["ends_at"]!.GetValue<string>(), Is.EqualTo("2027-01-21T10:30:00+05:30"));
        Assert.That((await Ok(HttpMethod.Get, Route))["items"]![0]!["ends_at"]!.GetValue<string>(), Is.EqualTo("2027-01-21T10:30:00+05:30"));
    }

    [Test]
    public async Task The_list_is_newest_first_a_page_at_a_time()
    {
        await Create("grand");
        var second = await Create("mega");

        var page = await Ok(HttpMethod.Get, Route + "?pageSize=1");

        Assert.That((page["total"]!.GetValue<int>(), page["hasNext"]!.GetValue<bool>(), page["items"]!.AsArray().Count), Is.EqualTo((2, true, 1)));
        Assert.That(Id(page["items"]![0]!), Is.EqualTo(Id(second)));
        Assert.That((await Send(HttpMethod.Get, Route + "/abc")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Send(HttpMethod.Post, Route + "/999/copy")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // ---------------------------------------------------------------- TC-G1-01, TC-M1-01, TC-M1-02

    [Test]
    public async Task A_grand_quiz_cannot_be_saved_with_two_episodes()
    {
        var quiz = await Create("grand");

        var reply = await Put(quiz, body => body["episodes"] = Episodes(null, null));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_episodes"), Is.EqualTo(1));
    }

    [Test]
    public async Task Episodes_are_added_moved_and_removed_without_gaps_in_their_numbers()
    {
        var quiz = await Create("mega");
        var three = await Save(quiz, body =>
        {
            body["episodes"]!.AsArray().Add(new JsonObject { ["starts_at"] = "2027-01-03T21:00:00+05:30" });
            body["episodes"]!.AsArray().Add(new JsonObject { ["starts_at"] = "2027-01-04T21:00:00+05:30" });
        });
        var ids = three["episodes"]!.AsArray().Select(e => e!["id"]!.GetValue<int>()).ToList();
        await SaveQuestions(Id(quiz), 3, Version(three), Question("Third?", 2, 1));
        var read = await Read(quiz);

        var moved = await Save(read, body =>
        {
            var episodes = body["episodes"]!.AsArray();
            episodes.RemoveAt(0);
            episodes[0]!["starts_at"] = "2027-01-05T21:00:00+05:30";
        });

        Assert.That(moved["episodes"]!.AsArray().Select(e => (e!["id"]!.GetValue<int>(), e["number"]!.GetValue<int>(), e["question_count"]!.GetValue<int>())), Is.EqualTo((List<(int, int, int)>)[(ids[1], 1, 0), (ids[2], 2, 1)]), "questions follow their episode");
        Assert.That(moved["episodes"]![0]!["starts_at"]!.GetValue<string>(), Is.EqualTo("2027-01-05T21:00:00+05:30"));

        var late = await Put(moved, body =>
        {
            body["ends_at"] = "2027-01-04T00:00:00+05:30";
        });
        Assert.That(late.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), late.Body);

        var foreign = await Put(moved, body => body["episodes"]![0]!["id"] = 999);
        Assert.That(foreign.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), foreign.Body);
    }

    [Test]
    public async Task An_episode_with_questions_is_removed_only_when_the_save_says_so()
    {
        var quiz = await Create("mega");
        var two = await Save(quiz, body => body["episodes"]!.AsArray().Add(new JsonObject()));
        await SaveQuestions(Id(quiz), 2, Version(two), Question("Second?", 2, 1));
        var read = await Read(quiz);
        void Remove(JsonObject body) => body["episodes"]!.AsArray().RemoveAt(1);

        var refused = await Put(read, Remove);

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Conflict), refused.Body);
        Assert.That((await Read(quiz)).ToJsonString(), Is.EqualTo(read.ToJsonString()), "nothing changes");
        await Save(read, body =>
        {
            Remove(body);
            body["remove_questions"] = true;
        });
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_episodes"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_questions"), Is.Zero);
    }

    // ---------------------------------------------------------------- TC-SAVE-01

    [Test]
    public async Task The_second_of_two_saves_at_the_same_version_is_409_and_the_first_stays()
    {
        var quiz = await Create("grand");

        await Save(quiz, body => body["title"] = "First");
        var second = await Put(quiz, body => body["title"] = "Second", OtherAdmin);
        var questions = await PutQuestions(Id(quiz), 1, 1, Question("Late?", 2, 1));

        Assert.That((second.Status, questions.Status), Is.EqualTo((HttpStatusCode.Conflict, HttpStatusCode.Conflict)));
        Assert.That((await Read(quiz))["title"]!.GetValue<string>(), Is.EqualTo("First"));
        Assert.That(await MembershipTestKit.CountAsync("assessment.competition_questions"), Is.Zero);
    }
}
