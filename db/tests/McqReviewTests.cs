using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The MCQ page, release 2 (issue 648): assigning translations to reviewers, what a reviewer may reach and what Home says (MCQT-R17 to R21). Synthetic rows only.
/// </summary>
[TestFixture]
public sealed class McqReviewTests
{
    private const int Editor = McqWorld.Editor;
    private const int Nobody = McqWorld.Nobody;
    private const int Reviewer = McqWorld.Reviewer;
    private const int Second = McqWorld.Second;
    private const int SuperAdmin = McqWorld.SuperAdmin;

    private McqWorld world = null!;

    [SetUp]
    public async Task SeedAsync() => world = await McqWorld.CreateAsync();

    [TearDown]
    public void Stop() => world.Dispose();

    private Task<MembershipTestKit.Reply> Send(HttpMethod method, string path, string? json = null, int caller = Editor) => world.Send(method, path, json, caller);

    private static JsonNode Ok(MembershipTestKit.Reply reply) => McqWorld.Ok(reply);

    private static void Refused(MembershipTestKit.Reply reply, HttpStatusCode status, string detail) => McqWorld.Refused(reply, status, detail);

    private static string Text(int version, string name = "One") => McqWorld.Text(version, name);

    private Task<int> CreateAsync(string tail) => world.CreateAsync(tail);

    private async Task SaveAsync(int id, string language) => Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/{language}", Text(0)));

    private static Task SetStateAsync(int id, string language, string state) => TestDatabase.ExecuteAsync(
        $"update assessment.mcq_texts set state = '{state}' where set_id = {id} and language = '{language}'");

    private Task<MembershipTestKit.Reply> AssignAsync(string language, IEnumerable<int> ids, int? token, int caller = Editor) => Send(
        HttpMethod.Post, "/standard-mcqs/assign",
        $$"""{"language":"{{language}}","ids":[{{string.Join(',', ids)}}],"token":{{token?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}}}""",
        caller);

    private static int Assigned(MembershipTestKit.Reply reply) => Ok(reply)["assigned"]!.GetValue<int>();

    private static Task<long> InboxAsync(int token) => MembershipTestKit.CountAsync("notifications.user_notifications", $"user_token = {token}");

    private static async Task<string> InUseAsync(int languageId) => await TestDatabase.ScalarAsync<string>(
        $"select coalesce(string_agg(q.question::text, ';' order by q.id), '') from assessment.standard_mcqs m join assessment.standard_mcq_questions q on q.mcq_code = m.code where m.language_id = {languageId}",
        TestDatabase.OwnerConnection);

    private static async Task<string> StatesAsync(int id) => await TestDatabase.ScalarAsync<string>(
        $"select string_agg(language || ' ' || state, ';' order by language) from assessment.mcq_texts where set_id = {id}", TestDatabase.OwnerConnection);

    private async Task<(int Id, string Approve)> TranslatedAsync(string englishQuestion, string translatedQuestion)
    {
        await world.TermAsync("gu", "topic", "Aqaed", "અકાએદ");
        await world.TermAsync("gu", "subject", "Book", "કિતાબ");
        var id = await CreateAsync("T-01");
        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", McqWorld.Text(1, questions: McqWorld.Question.Replace("Q1", englishQuestion))));
        await world.ApproveAsync(id, "en", 2);
        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", McqWorld.Text(0, questions: translatedQuestion)));
        return (id, $"/standard-mcqs/sets/{id}/texts/gu/approve");
    }

    // ---------------------------------------------------------------- the checks, putting in use and look again

    [Test]
    public async Task TC_MCQT_R1_01_A_translation_short_of_a_field_is_refused_and_a_right_one_gets_the_code_of_the_English()
    {
        var (id, approve) = await TranslatedAsync("Q1", McqWorld.Question.Replace("\"why\"", "null"));

        Refused(
            await Send(HttpMethod.Post, approve, """{"version":1}"""), HttpStatusCode.UnprocessableEntity,
            "Question 1: the reason of the first other answer is filled in the English and empty here.");

        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", McqWorld.Text(1)));
        await world.ApproveAsync(id, "gu", 2);
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(code::text, ';' order by language_id) from assessment.standard_mcqs", TestDatabase.OwnerConnection),
            Is.EqualTo("EN-T-01;GU-T-01"));
    }

    [Test]
    public async Task TC_MCQT_R3_01_Changed_Arabic_and_an_English_draft_are_refused()
    {
        const string Verse = "إِنَّا أَعْطَيْنَاكَ";
        var (id, approve) = await TranslatedAsync(Verse, McqWorld.Question.Replace("Q1", "પ્ર " + Verse[..^1]));

        Refused(await Send(HttpMethod.Post, approve, """{"version":1}"""), HttpStatusCode.UnprocessableEntity, "Question 1: the Arabic of the question is not as in the English.");
        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", McqWorld.Text(1, questions: McqWorld.Question.Replace("Q1", "પ્ર " + Verse.Replace(" ", "   ")))));
        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", McqWorld.Text(2, "Other", McqWorld.Question.Replace("Q1", Verse))));
        Refused(await Send(HttpMethod.Post, approve, """{"version":2}"""), HttpStatusCode.UnprocessableEntity, "The English is being changed. Put it in use first.");
        await world.ApproveAsync(id, "en", 3);
        await world.ApproveAsync(id, "gu", 2);
    }

    [Test]
    public async Task TC_MCQT_R4_01_A_draft_is_not_among_the_MCQs_classes_are_offered_and_TC_MCQT_R12_01_a_reviewer_puts_it_there()
    {
        var (id, approve) = await TranslatedAsync("Q1", McqWorld.Question.Replace("Q1", "પ્ર1"));
        Assert.That(Assigned(await AssignAsync("gu", [id], Reviewer)), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("assessment.v_standard_mcqs", "language_id = 3"), Is.Zero);

        Ok(await Send(HttpMethod.Post, approve, """{"version":1}""", Reviewer));

        Assert.That(await MembershipTestKit.CountAsync("assessment.v_standard_mcqs", "language_id = 3 and level_id = 3"), Is.EqualTo(1));
        Assert.That(await InUseAsync(3), Is.EqualTo("પ્ર1"));
    }

    [Test]
    public async Task TC_MCQT_R13_01_Other_English_words_mark_the_translations_in_use_for_another_look()
    {
        var (id, _) = await TranslatedAsync("Q1", McqWorld.Question.Replace("Q1", "પ્ર1"));
        await world.ApproveAsync(id, "gu", 1);

        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", McqWorld.Text(2)));
        await world.ApproveAsync(id, "en", 3);
        Assert.That(await StatesAsync(id), Is.EqualTo("en in_use;gu in_use"), "the same words");

        Ok(await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/withdraw", """{"version":3}"""));
        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", McqWorld.Text(3, "Other")));
        await world.ApproveAsync(id, "en", 4);
        Assert.That(await StatesAsync(id), Is.EqualTo("en in_use;gu look_again"), "taken out, edited and put in use");
        Assert.That(await InUseAsync(3), Is.EqualTo("પ્ર1"));

        await world.ApproveAsync(id, "gu", 1);
        Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", McqWorld.Text(4, "Third")));
        await world.ApproveAsync(id, "en", 5);
        Assert.That(await StatesAsync(id), Is.EqualTo("en in_use;gu look_again"));
    }

    // ---------------------------------------------------------------- the list, assigning and its alert

    [Test]
    public async Task TC_MCQT_R17_01_The_list_is_filtered_by_state_and_by_who_has_it()
    {
        int[] ids = [await CreateAsync("T-01"), await CreateAsync("T-02"), await CreateAsync("T-03"), await CreateAsync("T-04")];
        foreach (var id in ids[1..])
        {
            await SaveAsync(id, "gu");
        }

        await SetStateAsync(ids[2], "gu", "look_again");
        await SetStateAsync(ids[3], "gu", "in_use");
        async Task<string> Codes(string query) => string.Join(
            ',', Ok(await Send(HttpMethod.Get, "/standard-mcqs/sets" + query))["sets"]!.AsArray().Select(s => s!["code"]!.GetValue<string>()));

        Assert.That(await Codes("?language=gu&state=missing"), Is.EqualTo("T-01"));
        Assert.That(await Codes("?language=gu&state=draft"), Is.EqualTo("T-02"));
        Assert.That(await Codes("?language=gu&state=look_again"), Is.EqualTo("T-03"));
        Assert.That(await Codes("?language=gu&state=in_use"), Is.EqualTo("T-04"));
        Assert.That(await Codes("?language=ur&state=missing"), Is.EqualTo("T-01,T-02,T-03,T-04"));

        Assert.That(Assigned(await AssignAsync("gu", ids[..2], Reviewer)), Is.EqualTo(2));

        var first = Ok(await Send(HttpMethod.Get, "/standard-mcqs/sets"))["sets"]![0]!;
        Assert.That(first["guAssignee"]!["token"]!.GetValue<int>(), Is.EqualTo(Reviewer));
        Assert.That(first["guAssignee"]!["name"]!.GetValue<string>(), Is.EqualTo("Page Reviewer"));
        Assert.That(first["urAssignee"], Is.Null);
        Assert.That(await Codes($"?assignee={Reviewer}"), Is.EqualTo("T-01,T-02"));
        Assert.That(await Codes($"?assignee={Reviewer}&language=ur"), Is.Empty);
        Assert.That(await Codes($"?assignee={Second}"), Is.Empty);
    }

    [Test]
    public async Task TC_MCQT_R21_01_One_alert_for_the_whole_lot()
    {
        var ids = new List<int>();
        for (var i = 1; i <= 12; i++)
        {
            ids.Add(await CreateAsync($"T-{i:00}"));
        }

        Assert.That(Assigned(await AssignAsync("gu", ids, Reviewer)), Is.EqualTo(12));
        Assert.That(Assigned(await AssignAsync("gu", ids, Reviewer)), Is.Zero);
        Assert.That(Assigned(await AssignAsync("ur", ids, Second)), Is.EqualTo(12));

        Assert.That(await InboxAsync(Reviewer), Is.EqualTo(1));
        Assert.That(await InboxAsync(Second), Is.EqualTo(1));
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                "select string_agg(title || '|' || body || '|' || action_link, ';' order by notification_id) from notifications.notifications", TestDatabase.OwnerConnection),
            Is.EqualTo(
                "Standard MCQs|12 standard MCQs in Gujarati are assigned to you.|/standard-mcqs/reviews;"
                + "Standard MCQs|12 standard MCQs in Roman Urdu are assigned to you.|/standard-mcqs/reviews"));

        // The same words again, to the same person, still reach the inbox.
        Assert.That(Assigned(await AssignAsync("gu", ids, null)), Is.EqualTo(12));
        Assert.That(await MembershipTestKit.CountAsync("assessment.mcq_assignments", "language = 'gu'"), Is.Zero);
        Assert.That(Assigned(await AssignAsync("gu", ids, Reviewer)), Is.EqualTo(12));
        Assert.That(await InboxAsync(Reviewer), Is.EqualTo(2));
    }

    [Test]
    public async Task TC_MCQT_R21_01_A_refused_assignment_alerts_nobody()
    {
        var id = await CreateAsync("T-01");

        Refused(await AssignAsync("gu", [id], Nobody), HttpStatusCode.UnprocessableEntity, "This member does not have the permission to review MCQs.");
        Refused(await AssignAsync("en", [id], Reviewer), HttpStatusCode.UnprocessableEntity, "Choose a language to be reviewed");
        Refused(await AssignAsync("gu", [], Reviewer), HttpStatusCode.UnprocessableEntity, "Choose at least one MCQ");
        Refused(await AssignAsync("gu", Enumerable.Range(1, 501), Reviewer), HttpStatusCode.UnprocessableEntity, "Assign at most 500 MCQs at once.");

        Assert.That(await MembershipTestKit.CountAsync("assessment.mcq_assignments", "true"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications", "true"), Is.Zero);
    }

    [Test]
    public async Task The_reviewers_are_those_who_hold_the_permission_by_role_or_by_name()
    {
        var reviewers = Ok(await Send(HttpMethod.Get, "/standard-mcqs/reviewers"))["reviewers"]!.AsArray();

        Assert.That(
            string.Join(',', reviewers.Select(r => $"{r!["token"]!.GetValue<int>()} {r["name"]!.GetValue<string>()}")),
            Is.EqualTo($"{SuperAdmin} Page Admin,{Reviewer} Page Reviewer,{Second} Second Reviewer"));
    }

    // ---------------------------------------------------------------- what a reviewer may reach

    [Test]
    public async Task TC_MCQT_R18_01_The_permission_is_given_by_the_present_route_and_taken_away_at_once()
    {
        var id = await CreateAsync("T-01");
        Refused(await AssignAsync("gu", [id], Nobody), HttpStatusCode.UnprocessableEntity, "This member does not have the permission to review MCQs.");

        var granted = await Send(
            HttpMethod.Post, $"/admin/permissions/members/{Nobody}/grants", """{"permission":"standard-mcqs:review:all","reason":"proofreading"}""", SuperAdmin);
        Assert.That(granted.Status, Is.EqualTo(HttpStatusCode.OK), granted.Body);
        Assert.That(Assigned(await AssignAsync("gu", [id], Nobody)), Is.EqualTo(1));
        Ok(await Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}", caller: Nobody));

        var grant = await TestDatabase.ScalarAsync<int>(
            "select g.id from access.user_permissions g join identity.users u on u.id = g.user_id "
            + $"where u.token = {Nobody} and g.permission = 'standard-mcqs:review:all'",
            TestDatabase.OwnerConnection);
        var revoked = await Send(HttpMethod.Post, $"/admin/permissions/grants/{grant}/revoke", """{"reason":"done"}""", SuperAdmin);
        Assert.That(revoked.Status, Is.EqualTo(HttpStatusCode.OK), revoked.Body);

        Refused(await Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}", caller: Nobody), HttpStatusCode.Forbidden, "You do not have permission to do that");
        Assert.That(Ok(await Send(HttpMethod.Get, "/me/mcq-reviews", caller: Nobody))["items"]!.AsArray(), Is.Empty);
        Assert.That(
            Ok(await Send(HttpMethod.Get, "/standard-mcqs/sets"))["sets"]![0]!["guAssignee"]!["name"]!.GetValue<string>(), Is.EqualTo("Page Nobody"));
    }

    [Test]
    public async Task TC_MCQT_R19_01_A_reviewer_reaches_the_assigned_MCQ_and_language_and_nothing_else()
    {
        var mine = await CreateAsync("T-01");
        var other = await CreateAsync("T-02");
        await SaveAsync(mine, "ur");
        Assert.That(Assigned(await AssignAsync("gu", [mine], Reviewer)), Is.EqualTo(1));
        Assert.That(Assigned(await AssignAsync("gu", [other], Second)), Is.EqualTo(1));

        var saved = Ok(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{mine}/texts/gu", Text(0, "એક"), Reviewer));
        var read = Ok(await Send(HttpMethod.Get, $"/standard-mcqs/sets/{mine}", caller: Reviewer));
        Assert.That(saved["state"]!.GetValue<string>(), Is.EqualTo("draft"));
        Assert.That(string.Join(',', read["texts"]!.AsArray().Select(t => t!["language"]!.GetValue<string>())), Is.EqualTo("en,gu"));
        Ok(await Send(HttpMethod.Get, $"/standard-mcqs/sets/{mine}/texts/gu/history", caller: Reviewer));

        foreach (var (method, path, body) in new (HttpMethod, string, string?)[]
                 {
                     (HttpMethod.Get, $"/standard-mcqs/sets/{other}", null),
                     (HttpMethod.Put, $"/standard-mcqs/sets/{other}/texts/gu", Text(0)),
                     (HttpMethod.Post, $"/standard-mcqs/sets/{other}/texts/gu/approve", """{"version":1}"""),
                     (HttpMethod.Get, $"/standard-mcqs/sets/{other}/texts/gu/history", null),
                     (HttpMethod.Put, $"/standard-mcqs/sets/{mine}/texts/ur", Text(1)),
                     (HttpMethod.Post, $"/standard-mcqs/sets/{mine}/texts/ur/approve", """{"version":1}"""),
                     (HttpMethod.Get, $"/standard-mcqs/sets/{mine}/texts/ur/history", null),
                     (HttpMethod.Put, $"/standard-mcqs/sets/{mine}/texts/en", Text(1)),
                     (HttpMethod.Post, $"/standard-mcqs/sets/{mine}/texts/en/approve", """{"version":1}"""),
                     (HttpMethod.Get, $"/standard-mcqs/sets/{mine}/texts/en/history", null),
                     (HttpMethod.Post, $"/standard-mcqs/sets/{mine}/texts/gu/withdraw", """{"version":1}"""),
                     (HttpMethod.Post, "/standard-mcqs/assign", $$"""{"language":"gu","ids":[{{mine}}],"token":null}"""),
                     (HttpMethod.Post, "/standard-mcqs/paste", """{"language":"gu","level":3,"text":"x","preview":true}"""),
                     (HttpMethod.Post, "/standard-mcqs/sets", """{"code":"EN-X","levels":[3],"topic":"t","questions":[]}"""),
                     (HttpMethod.Get, "/standard-mcqs/sets", null),
                     (HttpMethod.Get, "/standard-mcqs/reviewers", null),
                 })
        {
            var reply = await Send(method, path, body, Reviewer);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), $"{method} {path} {reply.Body}");
        }
    }

    [TestCase("POST", "/standard-mcqs/assign")]
    [TestCase("GET", "/standard-mcqs/reviewers")]
    public async Task Without_a_permission_the_new_editor_routes_are_refused(string method, string path)
    {
        var reply = await Send(new HttpMethod(method), path, method == "GET" ? null : "{}", Nobody);
        var unsigned = await world.SendUnsigned(new HttpMethod(method), path);

        Refused(reply, HttpStatusCode.Forbidden, "You do not have permission to do that");
        Assert.That(unsigned.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    // ---------------------------------------------------------------- Home

    [Test]
    public async Task TC_MCQT_R20_01_Home_counts_what_is_to_be_checked_apart_from_what_waits_for_a_draft()
    {
        int[] ids = [await CreateAsync("T-01"), await CreateAsync("T-02"), await CreateAsync("T-03"), await CreateAsync("T-04")];
        foreach (var id in ids[1..])
        {
            await SaveAsync(id, "gu");
        }

        await SetStateAsync(ids[2], "gu", "look_again");
        await SetStateAsync(ids[3], "gu", "in_use");
        Assert.That(Assigned(await AssignAsync("gu", ids, Reviewer)), Is.EqualTo(4));

        var mine = Ok(await Send(HttpMethod.Get, "/me/mcq-reviews", caller: Reviewer));

        Assert.That(mine["toCheck"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(mine["toDraft"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(
            string.Join(';', mine["items"]!.AsArray().Select(i => $"{i!["setId"]} {i["language"]} {i["code"]} {i["subject"]} {i["name"]} {i["state"]}")),
            Is.EqualTo($"{ids[0]} gu GU-T-01 Book T-01 missing;{ids[1]} gu GU-T-02 Book T-02 draft;{ids[2]} gu GU-T-03 Book T-03 look_again"));
        var none = Ok(await Send(HttpMethod.Get, "/me/mcq-reviews", caller: Nobody));
        Assert.That(none["toCheck"]!.GetValue<int>() + none["toDraft"]!.GetValue<int>() + none["items"]!.AsArray().Count, Is.Zero);
        Assert.That((await world.SendUnsigned(HttpMethod.Get, "/me/mcq-reviews")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
