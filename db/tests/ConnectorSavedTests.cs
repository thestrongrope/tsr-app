using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using NUnit.Framework;
using Tsr.Platform.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// Saved and latest questions (issue 535 part two): the connector's latest_questions, save_question and run_saved, the routes of the latest questions and of short names,
/// and who may ask, save and share. Shares the connector host and helpers of <see cref="ConnectorTests"/>.
/// </summary>
public sealed partial class ConnectorTests
{
    private static readonly string[] EntryParts = ["key", "title", "description", "layout"];
    private const string Questions = "/report-questions";
    private const string TakenByCommon = "A shared report already uses the short name ";
    private const string BadName = "The short name needs 2 to 40 letters, digits or dashes";

    private static string Text(JsonNode? node) => node is null ? "-" : node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node.ToJsonString();

    private async Task<int> QuestionAsync(int person, string arguments) => (await AnswerAsync(person, "ask", arguments))["question"]!.GetValue<int>();

    private async Task<JsonNode> RouteAsync(int person, HttpMethod method, string url, string? body = null, HttpStatusCode status = HttpStatusCode.OK)
    {
        var reply = await kit.SendAsync(person, method, url, body);
        Assert.That(reply.Status, Is.EqualTo(status), $"{person} {method} {url} {reply.Body}");
        return reply.Json!;
    }

    private async Task DoneAsync(int person, HttpMethod method, string url, string? body = null)
    {
        var reply = await kit.SendAsync(person, method, url, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NoContent), $"{person} {method} {url} {reply.Body}");
    }

    private async Task RefusedRouteAsync(int person, HttpMethod method, string url, string? body, HttpStatusCode status, string detail)
    {
        var reply = await kit.SendAsync(person, method, url, body);
        Assert.That((reply.Status, Text(reply.Json?["detail"])), Is.EqualTo((status, detail)), $"{person} {method} {url} {body}");
    }

    private async Task<string> SavedKeyAsync(int person, string body) =>
        Text((await RouteAsync(person, HttpMethod.Post, "/saved-reports", body, HttpStatusCode.Created))["key"]);

    private Task ShareAsync(int person, string key) => DoneAsync(person, HttpMethod.Put, $"/saved-reports/{key}/sharing", """{"shared":true}""");

    private static string Named(string shortName, string columns = """["class","held"]""") =>
        $$"""{"title":"Kept {{shortName}}","shortName":"{{shortName}}","columns":{{columns}}}""";

    private static Task GrantSharingAsync(int person) => TestDatabase.ExecuteAsync(
        $"insert into access.user_permissions (user_id, permission) select id, 'saved-reports:create:all' from identity.users where token = {person}");

    private static List<JsonNode> Entries(JsonNode list) => [.. list["groups"]!.AsArray().SelectMany(g => g!["reports"]!.AsArray().Select(r => r!))];

    private static List<string> ClassCodes(JsonNode answer) => [.. answer["rows"]!.AsArray().Select(r => r!["cells"]![0]!.GetValue<string>())];

    [Test]
    public async Task TC_REP_R89_01_a_coordinator_asks_previews_saves_and_changes_but_does_not_share()
    {
        await RouteAsync(Coordinator, HttpMethod.Get, "/saved-reports/figures");
        await RouteAsync(Coordinator, HttpMethod.Post, "/saved-reports/preview", """{"columns":["class"]}""");
        var key = await SavedKeyAsync(Coordinator, Named("mine"));
        await RouteAsync(Coordinator, HttpMethod.Put, "/saved-reports/" + key, Named("mine-2"));
        await RouteAsync(Coordinator, HttpMethod.Get, $"/saved-reports/{key}/definition");
        var run = await RouteAsync(Coordinator, HttpMethod.Get, "/saved-reports/" + key);

        await RefusedRouteAsync(Coordinator, HttpMethod.Put, $"/saved-reports/{key}/sharing", """{"shared":true}""", HttpStatusCode.Forbidden, Refused);

        Assert.That(run["made"]!["canChange"]!.GetValue<bool>(), Is.True);
        Assert.That((await AnswerAsync(Narrow, "list_reports"))["canAsk"]!.GetValue<bool>(), Is.True);
        await AnswerAsync(Narrow, "list_figures");
        await AnswerAsync(Narrow, "ask", """{"columns":["class"]}""");
    }

    [Test]
    public async Task TC_REP_R89_02_a_gender_admin_shares_only_with_a_grant_by_name()
    {
        foreach (var admin in new[] { GentsAdmin, LadiesAdmin })
        {
            var key = await SavedKeyAsync(admin, Named("kept"));
            await RefusedRouteAsync(admin, HttpMethod.Put, $"/saved-reports/{key}/sharing", """{"shared":true}""", HttpStatusCode.Forbidden, Refused);
        }

        await GrantSharingAsync(GentsAdmin);

        await ShareAsync(GentsAdmin, await SavedKeyAsync(GentsAdmin, Named("common")));
    }

    [Test]
    public async Task TC_REP_R90_01_a_question_saved_through_an_app_is_private_and_marked_for_its_maker()
    {
        var saved = await AnswerAsync(Coordinator, "save_question", """{"shortName":"by-app","columns":["class","held"],"days":7}""");
        var key = saved["key"]!.GetValue<string>();

        var mine = Entries(await RouteAsync(Coordinator, HttpMethod.Get, "/saved-reports")).Single(e => Text(e["key"]) == key);

        Assert.That((Text(mine["shortName"]), Text(mine["madeWith"]), Text(mine["mine"])), Is.EqualTo(("by-app", "Claude Code", "true")));
        await RouteAsync(Super, HttpMethod.Get, "/saved-reports/" + key, status: HttpStatusCode.NotFound);
        await GrantSharingAsync(Coordinator);
        await ShareAsync(Coordinator, key);
        var theirs = Entries(await RouteAsync(Super, HttpMethod.Get, "/saved-reports")).Single(e => Text(e["key"]) == key);
        Assert.That((theirs.AsObject().ContainsKey("madeWith"), Text(theirs["shortName"]), Text(theirs["mine"])), Is.EqualTo((false, "by-app", "false")));
        var ready = Entries(await RouteAsync(Super, HttpMethod.Get, "/saved-reports")).Single(e => Text(e["key"]) == "weekly");
        Assert.That(ready.AsObject().Select(p => p.Key), Is.EquivalentTo(EntryParts));
        Assert.That(Entries(await AnswerAsync(Super, "list_reports")).Single(e => Text(e["key"]) == key)["shortName"]!.GetValue<string>(), Is.EqualTo("by-app"));
    }

    [Test]
    public async Task TC_REP_R100_01_a_short_name_is_taken_once_by_a_person_whatever_the_capitals()
    {
        await SavedKeyAsync(Coordinator, Named("Mumbai-Weekly"));

        await RefusedRouteAsync(Coordinator, HttpMethod.Post, "/saved-reports", Named("mumbai-weekly"), HttpStatusCode.UnprocessableEntity, "You already use the short name mumbai-weekly");
        Assert.That(await RefusalAsync(Coordinator, "save_question", """{"shortName":"MUMBAI-WEEKLY","columns":["class"]}"""), Is.EqualTo("You already use the short name MUMBAI-WEEKLY"));
        await SavedKeyAsync(Super, Named("mumbai-weekly"));
    }

    [TestCase("a")]
    [TestCase("-ab")]
    [TestCase("12")]
    [TestCase("two words")]
    [TestCase("caf\u00e9")]
    [TestCase("a1234567890123456789012345678901234567890")]
    public async Task TC_REP_R100_02_a_short_name_of_the_wrong_form_is_refused(string name)
    {
        await RefusedRouteAsync(Super, HttpMethod.Post, "/saved-reports", Named(name), HttpStatusCode.UnprocessableEntity, BadName);
        Assert.That(await MembershipTestKit.CountAsync("platform.made_reports"), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R100_03_the_maker_alone_sets_changes_and_clears_a_short_name_and_a_change_without_one_keeps_it()
    {
        var key = await SavedKeyAsync(Coordinator, Named("first"));
        var url = $"/saved-reports/{key}/short-name";
        async Task<string> NameAsync() => Text(Entries(await RouteAsync(Coordinator, HttpMethod.Get, "/saved-reports")).Single(e => Text(e["key"]) == key)["shortName"]);

        await RouteAsync(Coordinator, HttpMethod.Put, "/saved-reports/" + key, """{"title":"Changed","columns":["class"]}""");
        Assert.That(await NameAsync(), Is.EqualTo("first"));
        await DoneAsync(Coordinator, HttpMethod.Put, url, """{"shortName":" second "}""");
        Assert.That(await NameAsync(), Is.EqualTo("second"));
        await DoneAsync(Coordinator, HttpMethod.Put, url, """{"shortName":null}""");
        Assert.That(await NameAsync(), Is.EqualTo("-"));

        await RefusedRouteAsync(Coordinator, HttpMethod.Put, url, "{}", HttpStatusCode.UnprocessableEntity, BadName);
        await RefusedRouteAsync(Coordinator, HttpMethod.Put, url, """{"shortName":7}""", HttpStatusCode.UnprocessableEntity, BadName);
        await RefusedRouteAsync(Super, HttpMethod.Put, url, """{"shortName":"mine"}""", HttpStatusCode.NotFound, "Report not found");
        await GrantSharingAsync(Coordinator);
        await ShareAsync(Coordinator, key);
        await RefusedRouteAsync(Super, HttpMethod.Put, url, """{"shortName":"mine"}""", HttpStatusCode.Forbidden, Refused);
        await RefusedRouteAsync(Super, HttpMethod.Put, "/saved-reports/weekly/short-name", """{"shortName":"mine"}""", HttpStatusCode.UnprocessableEntity, "A ready-made report cannot be changed");
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Put, url, """{"shortName":"x1"}""")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        await RefusedRouteAsync(Plain, HttpMethod.Put, url, """{"shortName":"x1"}""", HttpStatusCode.Forbidden, Refused);
    }

    [Test]
    public async Task TC_REP_R101_01_a_saved_question_run_a_week_later_answers_for_that_days_period_as_the_route_does()
    {
        var saved = await AnswerAsync(Super, "save_question", """{"shortName":"weekly-held","columns":["class","held"],"days":7}""");
        var first = await AnswerAsync(Super, "run_saved", """{"name":"weekly-held"}""");

        clock.Now += TimeSpan.FromDays(7);
        var later = await AnswerAsync(Super, "run_saved", """{"name":"WEEKLY-HELD"}""");
        var route = await RouteAsync(Super, HttpMethod.Get, "/saved-reports/" + Text(saved["key"]));

        Assert.That(first["period"]!.ToJsonString(), Is.Not.EqualTo(later["period"]!.ToJsonString()));
        Assert.That(later["period"]!.ToJsonString(), Is.EqualTo(route["filters"]!["period"]!.ToJsonString()));
        Assert.That(Cells(later["rows"]), Is.EqualTo(Cells(route["rows"])).And.Not.Empty);
        Assert.That((Text(later["key"]), Text(later["saved"])), Is.EqualTo((Text(saved["key"]), "Your own saved question")));
        var narrowed = await AnswerAsync(Super, "run_saved", """{"name":"weekly-held","from":"2026-12-01","to":"2026-12-07","gender":2}""");
        Assert.That((Text(narrowed["period"]!["from"]), Text(narrowed["filters"]!["gender"])), Is.EqualTo(("2026-12-01", "2")));
    }

    [Test]
    public async Task TC_REP_R101_02_a_common_question_gives_no_reader_a_row_outside_their_classes()
    {
        await ShareAsync(Super, await SavedKeyAsync(Super, Named("every-class")));
        var ran = 0;
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var mine = ClassCodes((await RouteAsync(reader, HttpMethod.Get, "/saved-reports/weekly?gender=" + gender))).ToHashSet();
                var called = await CallAsync(reader, "run_saved", $$"""{"name":"every-class","gender":{{gender}}}""");
                if (!called.IsError)
                {
                    Assert.That(ClassCodes(called.Json), Is.EquivalentTo(mine), $"{reader} {gender}: {called.Text}");
                    Assert.That(Text(called.Json["saved"]), Is.EqualTo(reader == Super ? "Your own saved question" : "A common saved question"));
                    Assert.That(called.Text, Does.Not.Contain("Wk Super"));
                    ran++;
                }
            }
        }

        Assert.That(ran, Is.GreaterThanOrEqualTo(Readers.Length));
    }

    [Test]
    public async Task TC_REP_R102_01_the_persons_own_name_wins_over_a_common_one_and_the_answer_says_so()
    {
        await ShareAsync(Super, await SavedKeyAsync(Super, Named("same", """["class"]""")));
        var own = await SavedKeyAsync(Coordinator, Named("Same"));

        var theirs = await AnswerAsync(Coordinator, "run_saved", """{"name":"same"}""");
        var common = await AnswerAsync(GentsAdmin, "run_saved", """{"name":"same"}""");

        Assert.That((Text(theirs["key"]), Text(theirs["saved"])), Is.EqualTo((own, "Your own saved question; a common one has the same short name")));
        Assert.That(Text(common["saved"]), Is.EqualTo("A common saved question"));
        Assert.That(common["columns"]!.AsArray(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R103_01_an_unknown_name_is_refused_with_the_names_there_are_and_no_others_private_ones()
    {
        Assert.That(await RefusalAsync(Coordinator, "run_saved", """{"name":"nothing"}"""), Is.EqualTo("There is no saved question nothing. None is saved yet."));
        await SavedKeyAsync(Super, Named("secret-one"));
        await ShareAsync(Super, await SavedKeyAsync(Super, Named("common-one")));
        await SavedKeyAsync(Coordinator, Named("My-one"));

        Assert.That(await RefusalAsync(Coordinator, "run_saved", """{"name":"secret-one"}"""), Is.EqualTo("There is no saved question secret-one. The names there are: common-one, My-one"));
        Assert.That(await RefusalAsync(Coordinator, "run_saved", "{}"), Is.EqualTo("Give name or question, one of them"));
        Assert.That(await RefusalAsync(Coordinator, "run_saved", """{"name":"my-one","question":1}"""), Is.EqualTo("Give name or question, one of them"));
        Assert.That(await RefusalAsync(Coordinator, "run_saved", """{"question":99}"""), Is.EqualTo("Question not found"));
    }

    [Test]
    public async Task TC_REP_R104_01_the_latest_questions_are_listed_newest_first_and_a_repeated_one_once()
    {
        static string Asked(int i) => $$"""{"columns":["class","held"],"conditions":[{"field":"held","is":"atLeast","value":{{i}}}]}""";
        for (var i = 0; i < 25; i++)
        {
            await QuestionAsync(Super, Asked(i));
        }

        var again = await QuestionAsync(Super, Asked(3));
        await RefusalAsync(Super, "ask", """{"columns":["income"]}""");
        var part = await AnswerAsync(Super, "ask", """{"columns":["class"],"offset":200}""");

        var latest = (await AnswerAsync(Super, "latest_questions"))["questions"]!.AsArray();
        var every = (await RouteAsync(Super, HttpMethod.Get, Questions + "?count=200"))["questions"]!.AsArray();

        Assert.That(part.AsObject().ContainsKey("question"), Is.False);
        Assert.That(every, Has.Count.EqualTo(25));
        Assert.That(latest, Has.Count.EqualTo(20));
        Assert.That(latest.Select(q => q!["question"]!.GetValue<int>()), Is.EqualTo(every.Take(20).Select(q => int.Parse(Text(q!["key"])["asked-".Length..], System.Globalization.CultureInfo.InvariantCulture))));
        Assert.That((latest[0]!["question"]!.GetValue<int>(), latest[0]!["times"]!.GetValue<int>()), Is.EqualTo((again, 2)));
        Assert.That(Text(latest[1]!["description"]), Is.EqualTo("Only rows with Held at least 24"));
        Assert.That(
            (Text(every[0]!["title"]), Text(every[0]!["app"]), Text(every[0]!["canSave"]), Text(every[0]!["needsDays"]), Text(every[0]!["search"]), Text(every[0]!["from"])),
            Is.EqualTo(("Class, Held", "Claude Code", "true", "false", "-", "-")));
        Assert.That(every[0]!["askedAt"]!.GetValue<string>(), Does.Match(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$"));
        Assert.That((await AnswerAsync(Super, "latest_questions", """{"count":2}"""))["questions"]!.AsArray(), Has.Count.EqualTo(2));
        Assert.That(await RefusalAsync(Super, "latest_questions", """{"count":201}"""), Is.EqualTo("Count must be a number from 1 to 200"));
        foreach (var count in new[] { "0", "201", "x" })
        {
            await RefusedRouteAsync(Super, HttpMethod.Get, Questions + "?count=" + count, null, HttpStatusCode.UnprocessableEntity, "Count must be a number from 1 to 200");
        }

        Assert.That((await RouteAsync(GentsAdmin, HttpMethod.Get, Questions))["questions"]!.AsArray(), Is.Empty);
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, Questions)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        await RefusedRouteAsync(Plain, HttpMethod.Get, Questions, null, HttpStatusCode.Forbidden, Refused);
    }

    [Test]
    public async Task TC_REP_R105_01_a_kept_question_holds_no_answer_and_only_its_owner_opens_and_removes_it()
    {
        var number = await QuestionAsync(Super, """{"columns":["class","teacher","held"],"conditions":[{"field":"city","is":"oneOf","values":["Solo"]}],"level":"miqdad","search":"alif"}""");
        var url = "/saved-reports/asked-" + number;

        var kept = await TestDatabase.ScalarAsync<string>("select string_agg(q::text, ';') from platform.report_questions q", TestDatabase.OwnerConnection);
        var listed = (await RouteAsync(Super, HttpMethod.Get, Questions))["questions"]![0]!;
        var run = await RouteAsync(Super, HttpMethod.Get, url + "?search=alif");
        var asked = await AnswerAsync(Super, "run_saved", $$"""{"question":{{number}}}""");

        Assert.That(kept, Does.Not.Contain("Wk Teacher").And.Not.Contain("WK-").And.Contain("alif"));
        Assert.That((Text(listed["search"]), Text(listed["canSave"])), Is.EqualTo(("alif", "false")));
        Assert.That(Text(listed["description"]), Is.EqualTo("Only classes with city Solo and level MIQDAD"));
        Assert.That(Cells(asked["rows"]), Is.EqualTo(Cells(run["rows"])).And.Not.Empty);
        Assert.That((Text(run["title"]), run.AsObject().ContainsKey("made"), Text(run["canCopy"])), Is.EqualTo(("Class, Teacher, Held", false, "true")));
        Assert.That((await RouteAsync(Super, HttpMethod.Get, url + "/definition"))["definition"]!["conditions"]!.AsArray(), Has.Count.EqualTo(2));
        Assert.That((await kit.DownloadAsync(Super, url + "/download?format=xlsx")).Status, Is.EqualTo(HttpStatusCode.OK));
        foreach (var path in new[] { url, url + "/definition", url + "/rows/98601?figure=held", url + "/download?format=xlsx" })
        {
            await RouteAsync(GentsAdmin, HttpMethod.Get, path, status: HttpStatusCode.NotFound);
        }

        await RefusedRouteAsync(Super, HttpMethod.Put, url, Named("no"), HttpStatusCode.NotFound, "Report not found");
        await RefusedRouteAsync(Super, HttpMethod.Put, url + "/sharing", """{"shared":true}""", HttpStatusCode.NotFound, "Report not found");
        await RefusedRouteAsync(Super, HttpMethod.Delete, url, null, HttpStatusCode.NotFound, "Report not found");
        await RefusedRouteAsync(Super, HttpMethod.Post, $"{Questions}/asked-{number}/save", """{"shortName":"with-search"}""", HttpStatusCode.UnprocessableEntity, "A search is not saved with a report");
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Delete, $"{Questions}/asked-{number}", null, HttpStatusCode.NotFound, "Question not found");
        await DoneAsync(Super, HttpMethod.Delete, $"{Questions}/asked-{number}");
        await RefusedRouteAsync(Super, HttpMethod.Delete, $"{Questions}/asked-{number}", null, HttpStatusCode.NotFound, "Question not found");
        await RouteAsync(Super, HttpMethod.Get, url, status: HttpStatusCode.NotFound);
    }

    [Test]
    public async Task TC_REP_R105_02_account_deletion_removes_the_persons_questions_and_no_others()
    {
        await TestDeletionKit.ResetAsync();
        using var deletions = new TestDeletionKit(new FakeFirebase());
        await TestDeletionKit.AddAdminAsync();
        var target = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Target, TestDeletionKit.TargetMobile, []);
        var other = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Bystander, TestDeletionKit.BystanderMobile, []);
        await TestDatabase.ExecuteAsync(
            "truncate platform.report_questions; insert into platform.report_questions (user_id, definition, first_asked_at, last_asked_at) "
            + $"values ({target}, '{{}}', now(), now()), ({other}, '{{}}', now(), now())");
        var requestId = await TestDeletionKit.AddRequestAsync(TestDeletionKit.Target);

        var reply = await deletions.CompleteAsync(TestDeletionKit.Admin, requestId);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_questions", $"user_id = {target}"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_questions", $"user_id = {other}"), Is.EqualTo(1));

        // A question still on its way when the deletion committed is not kept.
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        Assert.That(await MadeReports.KeepQuestionAsync(source, target, App, "{}", null, null, null, DateTimeOffset.UnixEpoch, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task TC_REP_R106_01_a_common_short_name_is_one_for_everyone_and_only_who_may_share_makes_one()
    {
        await ShareAsync(Super, await SavedKeyAsync(Super, Named("Common")));
        var second = await SavedKeyAsync(GentsAdmin, Named("common"));
        var url = $"/saved-reports/{second}/sharing";

        await RefusedRouteAsync(GentsAdmin, HttpMethod.Put, url, """{"shared":true}""", HttpStatusCode.Forbidden, Refused);
        await GrantSharingAsync(GentsAdmin);
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Put, url, """{"shared":true}""", HttpStatusCode.UnprocessableEntity, TakenByCommon + "common");
        await DoneAsync(GentsAdmin, HttpMethod.Put, $"/saved-reports/{second}/short-name", """{"shortName":"other"}""");
        await ShareAsync(GentsAdmin, second);
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Put, $"/saved-reports/{second}/short-name", """{"shortName":"COMMON"}""", HttpStatusCode.UnprocessableEntity, TakenByCommon + "COMMON");
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Put, "/saved-reports/" + second, Named("common"), HttpStatusCode.UnprocessableEntity, TakenByCommon + "common");
    }

    [Test]
    public async Task TC_REP_R106_02_two_at_once_under_one_name_give_one_and_a_refusal()
    {
        await GrantSharingAsync(GentsAdmin);
        var first = await SavedKeyAsync(Super, Named("race"));
        var second = await SavedKeyAsync(GentsAdmin, Named("race"));

        var shared = await Task.WhenAll(
            kit.SendAsync(Super, HttpMethod.Put, $"/saved-reports/{first}/sharing", """{"shared":true}"""),
            kit.SendAsync(GentsAdmin, HttpMethod.Put, $"/saved-reports/{second}/sharing", """{"shared":true}"""));
        var saved = await Task.WhenAll(
            kit.SendAsync(Coordinator, HttpMethod.Post, "/saved-reports", Named("twice")),
            kit.SendAsync(Coordinator, HttpMethod.Post, "/saved-reports", Named("twice")));

        Assert.That(shared.Select(r => r.Status), Is.EquivalentTo(new[] { HttpStatusCode.NoContent, HttpStatusCode.UnprocessableEntity }));
        Assert.That(saved.Select(r => r.Status), Is.EquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity }));
    }

    [Test]
    public async Task TC_REP_R104_02_a_latest_question_is_saved_under_a_short_name_with_days_when_it_has_fixed_dates()
    {
        var number = await QuestionAsync(Coordinator, """{"columns":["class","held"],"from":"2026-11-01","to":"2026-11-30","city":"solo"}""");
        var url = $"{Questions}/asked-{number}/save";
        var listed = (await RouteAsync(Coordinator, HttpMethod.Get, Questions))["questions"]![0]!;

        await RefusedRouteAsync(Coordinator, HttpMethod.Post, url, """{"shortName":"nov"}""", HttpStatusCode.UnprocessableEntity, "This question has fixed dates: give days (7, 28, 90 or 365)");
        await RefusedRouteAsync(Coordinator, HttpMethod.Post, url, """{"shortName":"nov","days":30}""", HttpStatusCode.UnprocessableEntity, "Days must be 7, 28, 90 or 365");
        await RefusedRouteAsync(Coordinator, HttpMethod.Post, url, """{"days":28}""", HttpStatusCode.UnprocessableEntity, BadName);
        await RefusedRouteAsync(Coordinator, HttpMethod.Post, url, """{"shortName":"nov","days":28,"title":"ab"}""", HttpStatusCode.UnprocessableEntity, "The title needs 3 to 80 characters");
        await RefusedRouteAsync(Super, HttpMethod.Post, url, """{"shortName":"nov","days":28}""", HttpStatusCode.NotFound, "Question not found");
        var key = Text((await RouteAsync(Coordinator, HttpMethod.Post, url, """{"shortName":"nov","days":28}""", HttpStatusCode.Created))["key"]);
        var saved = await AnswerAsync(Coordinator, "run_saved", """{"name":"nov"}""");

        Assert.That((Text(listed["from"]), Text(listed["to"]), Text(listed["needsDays"])), Is.EqualTo(("2026-11-01", "2026-11-30", "true")));
        Assert.That((Text(saved["key"]), Text(saved["title"]), Text(saved["period"]!["from"])), Is.EqualTo((key, "Class, Held", "2026-11-18")));
        Assert.That(Entries(await RouteAsync(Coordinator, HttpMethod.Get, "/saved-reports")).Single(e => Text(e["key"]) == key).AsObject().ContainsKey("madeWith"), Is.False);
        Assert.That((await RouteAsync(Coordinator, HttpMethod.Get, Questions))["questions"]!.AsArray(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_search_longer_than_100_characters_is_refused_and_not_kept()
    {
        await QuestionAsync(Coordinator, $$"""{"columns":["class"],"search":"{{new string('a', 100)}}"}""");

        Assert.That(
            await RefusalAsync(Coordinator, "ask", $$"""{"columns":["class"],"search":"{{new string('a', 101)}}"}"""), Is.EqualTo("The argument search must be at most 100 characters"));
        Assert.That((await RouteAsync(Coordinator, HttpMethod.Get, Questions))["questions"]!.AsArray(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R90_02_save_question_takes_a_questions_number_or_the_question_itself()
    {
        var number = await QuestionAsync(Coordinator, """{"columns":["held"],"groupBy":"level"}""");

        var byNumber = await AnswerAsync(Coordinator, "save_question", $$"""{"shortName":"levels","question":{{number}},"title":"Held by level"}""");

        Assert.That((Text(byNumber["shortName"]), Text(byNumber["title"])), Is.EqualTo(("levels", "Held by level")));
        Assert.That(Text((await AnswerAsync(Coordinator, "run_saved", """{"name":"levels"}"""))["title"]), Is.EqualTo("Held by level"));
        Assert.That(await RefusalAsync(Coordinator, "save_question", $$"""{"shortName":"x2","question":{{number}},"columns":["held"]}"""), Is.EqualTo("Give question, or what to ask, not both"));
        Assert.That(await RefusalAsync(Coordinator, "save_question", """{"shortName":"x2","question":999}"""), Is.EqualTo("Question not found"));
        Assert.That(await RefusalAsync(Coordinator, "save_question", """{"columns":["held"]}"""), Is.EqualTo("The argument shortName is required"));
        Assert.That(await RefusalAsync(Coordinator, "save_question", """{"shortName":"x2","columns":["held"],"search":"alif"}"""), Is.EqualTo("A search is not saved with a report"));
        Assert.That(await RefusalAsync(Coordinator, "save_question", """{"shortName":"x2","columns":["income"]}"""), Is.EqualTo("Unknown column: income"));
        Assert.That(await RefusalAsync(Coordinator, "save_question", """{"shortName":"x2","columns":["class"],"city":"Karchi"}"""), Is.EqualTo("Unknown city"));
        Assert.That(await MembershipTestKit.CountAsync("platform.made_reports"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R95_02_the_tools_of_saved_questions_are_recorded_by_their_kind()
    {
        await AnswerAsync(Super, "latest_questions");
        var key = (await AnswerAsync(Super, "save_question", """{"shortName":"logged","columns":["class"]}"""))["key"]!.GetValue<string>();
        var ran = await AnswerAsync(Super, "run_saved", """{"name":"logged"}""");
        await RefusalAsync(Super, "run_saved", """{"name":"a name of a person"}""");

        var rows = await LogAsync("concat_ws('|', app, kind, report_key, rows)");

        Assert.That(rows.Split(';'), Is.EqualTo(new[] { $"{App}|questions||0", $"{App}|save|{key}|0", $"{App}|run|{key}|{ran["totalRows"]}", $"{App}|run||0" }));
    }
}
