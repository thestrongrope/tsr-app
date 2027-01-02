using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// Drafts of standard MCQ translations through a member's AI app (issue 648 release 2, REP-R204 on): what it is offered, what it may save, and who has the two tools. Synthetic rows only.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string FindMcqsTool = "find_mcqs_to_translate";
    private const string SaveDraftsTool = "save_mcq_drafts";
    private const string McqQuestionJson = """{"question":"Q1","answer":"A1","option1":"b","option2":null,"option3":null,"reason1":"why","reason2":null,"reason3":null}""";
    private const string DraftedQuestion = """{"question":"પ્ર1","answer":"જ1","option1":"બ","reason1":"કારણ"}""";
    private const string Consent = """{"mcqs":true}""";

    private static readonly string[] McqTools = [FindMcqsTool, SaveDraftsTool];

    private async Task McqDraftWorldAsync()
    {
        await TeamWorldAsync();
        await TestDatabase.ExecuteAsync(
            "truncate assessment.standard_mcq_questions, assessment.standard_mcqs, assessment.mcq_sets, assessment.mcq_texts, assessment.mcq_text_history, "
            + "assessment.mcq_assignments, assessment.mcq_terms, assessment.mcq_archive, platform.outbox restart identity cascade");
        await ScreenedAsync(HttpMethod.Put, "/standard-mcqs/terms", """{"language":"gu","kind":"topic","english":"Aqaed","text":"અકાએદ"}""");
        await ScreenedAsync(HttpMethod.Put, "/standard-mcqs/terms", """{"language":"gu","kind":"subject","english":"Book","text":"કિતાબ"}""");
        allowing[Super] = Consent;
    }

    private async Task<int> LessonAsync(string tail, bool inUse = true, string subject = "Book")
    {
        var body = $$"""{"code":"EN-{{tail}}","levels":[3],"topic":"Aqaed","subject":"{{subject}}","lesson":"1","name":"{{tail}}","questions":[{{McqQuestionJson}}]}""";
        var reply = await ScreenAsync(HttpMethod.Post, "/standard-mcqs/sets", body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        var id = reply.Json!["id"]!.GetValue<int>();
        if (inUse)
        {
            await ScreenedAsync(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");
        }

        return id;
    }

    private static string GuText(int version, string question = DraftedQuestion) =>
        $$"""{"version":{{version}},"topic":"x","subject":"x","lesson":"1","name":"એક","questions":[{{question}}]}""";

    private static string Draft(int id, int version = 0, int englishVersion = 1, string question = DraftedQuestion) =>
        $$"""{"id":{{id}},"version":{{version}},"englishVersion":{{englishVersion}},"lesson":"૧","name":"એક","questions":[{{question}}]}""";

    private static string Drafts(params string[] drafts) => $$"""{"language":"gu","drafts":[{{string.Join(',', drafts)}}]}""";

    private async Task<List<int>> FoundAsync(int person) =>
        [.. (await AnswerAsync(person, FindMcqsTool, """{"language":"gu"}"""))["mcqs"]!.AsArray().Select(m => m!["id"]!.GetValue<int>())];

    private static async Task<string> McqTextsAsync() => (await TestDatabase.ScalarAsync<string>(
        "select coalesce(json_agg(t order by t.set_id, t.language), '[]')::text || (select count(*) from assessment.mcq_text_history) from assessment.mcq_texts t",
        TestDatabase.OwnerConnection))!;

    [Test]
    public async Task TC_REP_R205_01_TC_MCQT_R11_01_two_drafts_are_saved_and_the_one_with_a_fault_is_named()
    {
        await McqDraftWorldAsync();
        int[] ids = [await LessonAsync("T-01"), await LessonAsync("T-02"), await LessonAsync("T-03")];

        var found = await AnswerAsync(Super, FindMcqsTool, """{"language":"gu"}""");
        var first = found["mcqs"]![0]!;

        Assert.That(await FoundAsync(Super), Is.EqualTo(ids));
        Assert.That(
            ((string)first["code"]!, (string)first["english"]!["questions"]![0]!["question"]!, (int)first["englishVersion"]!, (int)first["version"]!),
            Is.EqualTo(("GU-T-01", "Q1", 1, 0)));
        Assert.That(found["terms"]!.AsArray().Select(t => (string)t!["text"]!), Is.EquivalentTo((string[])["અકાએદ", "કિતાબ"]));

        var saved = await AnswerAsync(
            Super, SaveDraftsTool, Drafts(Draft(ids[0]), Draft(ids[1], question: """{"question":"પ્ર","answer":"જ","option1":"બ"}"""), Draft(ids[2])));

        Assert.That((int)saved["saved"]!, Is.EqualTo(2));
        Assert.That(
            saved["results"]!.AsArray().Select(r => (string?)r!["fault"]),
            Is.EqualTo((string?[])[null, "Question 1: the reason of the first other answer is filled in the English and empty here.", null]));
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                "select string_agg(concat_ws(' ', set_id, code, topic, subject, state, by_ai), ';' order by set_id) from assessment.mcq_texts where language = 'gu'", TestDatabase.OwnerConnection),
            Is.EqualTo($"{ids[0]} GU-T-01 અકાએદ કિતાબ draft t;{ids[2]} GU-T-03 અકાએદ કિતાબ draft t"));
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                $"select string_agg(action || ' ' || by_token, ';') from assessment.mcq_text_history where language = 'gu' and set_id = {ids[0]}", TestDatabase.OwnerConnection),
            Is.EqualTo($"drafted:{App} {Super}"));
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                $"select string_agg(concat_ws(' ', kind, rows, app), ';') from platform.report_runs where kind like 'mcq%' and rows = 2", TestDatabase.OwnerConnection),
            Is.EqualTo($"mcq_draft 2 {App}"));
        // TC-MCQT-R4-01: a draft an app made reaches no class.
        Assert.That(await MembershipTestKit.CountAsync("assessment.v_standard_mcqs", "language_id = 3"), Is.Zero);
        Assert.That(
            (await ScreenedAsync(HttpMethod.Get, "/standard-mcqs/sets"))["sets"]!.AsArray().Select(s => (bool)s!["guByAi"]!), Is.EqualTo((bool[])[true, false, true]));
        // An untouched draft of an app is offered again, with its version, after those with no draft yet.
        var again = await AnswerAsync(Super, FindMcqsTool, """{"language":"gu"}""");
        Assert.That(again["mcqs"]!.AsArray().Select(m => (int)m!["version"]!), Is.EqualTo((int[])[0, 1, 1]));
    }

    [Test]
    public async Task TC_REP_R205_03_after_a_save_the_next_MCQs_without_a_draft_are_offered_without_an_offset()
    {
        await McqDraftWorldAsync();
        var ids = new List<int>();
        for (var i = 10; i < 21; i++)
        {
            ids.Add(await LessonAsync($"T-{i}"));
        }

        var reached = new List<int>();
        for (var round = 0; round < 2; round++)
        {
            var found = await FoundAsync(Super);
            await AnswerAsync(Super, SaveDraftsTool, Drafts([.. found.Select(id => Draft(id))]));
            reached.AddRange(found);
        }

        Assert.That(reached, Is.EqualTo(ids.Take(10)));
        Assert.That((await FoundAsync(Super))[0], Is.EqualTo(ids[10]));
    }

    [Test]
    public async Task TC_REP_R205_04_an_English_text_without_questions_is_neither_offered_nor_drafted()
    {
        await McqDraftWorldAsync();
        var empty = await LessonAsync("T-01");
        var whole = await LessonAsync("T-02");
        await TestDatabase.ExecuteAsync($"update assessment.mcq_texts set questions = '[]' where set_id = {empty}");

        Assert.That(await FoundAsync(Super), Is.EqualTo((int[])[whole]));
        var saved = await AnswerAsync(Super, SaveDraftsTool, Drafts($$"""{"id":{{empty}},"version":0,"englishVersion":1,"lesson":"1","name":"x","questions":[]}"""));

        Assert.That((string?)saved["results"]![0]!["fault"], Is.EqualTo("The English has no question."));
        Assert.That(await MembershipTestKit.CountAsync("assessment.mcq_texts", "language = 'gu'"), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R205_02_TC_MCQT_R11_02_a_text_that_is_a_persons_or_in_use_or_read_old_is_refused_and_unchanged()
    {
        await McqDraftWorldAsync();
        var inUse = await LessonAsync("T-01");
        var again = await LessonAsync("T-02");
        var persons = await LessonAsync("T-03");
        var approvedThenOut = await LessonAsync("T-04");
        var stale = await LessonAsync("T-05");
        var englishDraft = await LessonAsync("T-06", inUse: false);
        foreach (var id in (int[])[inUse, again, persons])
        {
            await ScreenedAsync(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", GuText(0));
        }

        await ScreenedAsync(HttpMethod.Post, $"/standard-mcqs/sets/{inUse}/texts/gu/approve", """{"version":1}""");
        await TestDatabase.ExecuteAsync($"update assessment.mcq_texts set state = 'look_again' where set_id = {again} and language = 'gu'");
        await AnswerAsync(Super, SaveDraftsTool, Drafts(Draft(approvedThenOut)));
        await ScreenedAsync(HttpMethod.Post, $"/standard-mcqs/sets/{approvedThenOut}/texts/gu/approve", """{"version":1}""");
        await ScreenedAsync(HttpMethod.Post, $"/standard-mcqs/sets/{approvedThenOut}/texts/gu/withdraw", """{"version":1}""");
        var before = await McqTextsAsync();

        var first = await AnswerAsync(
            Super, SaveDraftsTool, Drafts(Draft(inUse, 1), Draft(again, 1), Draft(persons, 1), Draft(approvedThenOut, 1), Draft(stale, 3)));
        var second = await AnswerAsync(Super, SaveDraftsTool, Drafts(Draft(stale, 0, 2), Draft(englishDraft), Draft(999)));

        Assert.That(
            first["results"]!.AsArray().Select(r => (string?)r!["fault"]),
            Is.EqualTo((string[])
            [
                "This MCQ is in use.", "This MCQ is to be looked at again.", "A person has edited this draft.", "A person has edited this draft.",
                "The text has changed since it was read. Find it again.",
            ]));
        Assert.That(
            second["results"]!.AsArray().Select(r => (string?)r!["fault"]),
            Is.EqualTo((string[])["The text has changed since it was read. Find it again.", "The English is being changed. Put it in use first.", "Standard MCQ not found"]));
        Assert.That(await McqTextsAsync(), Is.EqualTo(before));
        Assert.That(await FoundAsync(Super), Is.EqualTo((int[])[stale]));
        Assert.That(
            await RefusalAsync(Super, SaveDraftsTool, Drafts([.. Enumerable.Range(1, 6).Select(i => Draft(i))])), Is.EqualTo("Give 1 to 5 drafts"));
        Assert.That(await RefusalAsync(Super, FindMcqsTool, """{"language":"en"}"""), Is.EqualTo("The argument language must be ur or gu"));
    }

    [Test]
    public async Task TC_REP_R206_01_TC_MCQT_R11_03_a_reviewer_has_their_assigned_MCQs_only_and_the_tools_go_with_the_permission()
    {
        await McqDraftWorldAsync();
        var mine = await LessonAsync("T-01");
        var other = await LessonAsync("T-02");
        await GiveAsync(Coordinator, "standard-mcqs:review:all");
        await ScreenedAsync(HttpMethod.Post, "/standard-mcqs/assign", $$"""{"language":"gu","ids":[{{mine}}],"token":{{Coordinator}}}""");
        allowing[Coordinator] = Consent;

        Assert.That(await FoundAsync(Coordinator), Is.EqualTo((int[])[mine]));
        var saved = await AnswerAsync(Coordinator, SaveDraftsTool, Drafts(Draft(mine), Draft(other)));
        Assert.That(saved["results"]!.AsArray().Select(r => (string?)r!["fault"]), Is.EqualTo((string?[])[null, "Standard MCQ not found"]));
        // An editor is offered those assigned to them first.
        await ScreenedAsync(HttpMethod.Post, "/standard-mcqs/assign", $$"""{"language":"gu","ids":[{{other}}],"token":{{Super}}}""");
        Assert.That(await FoundAsync(Super), Is.EqualTo((int[])[other, mine]));

        await TestDatabase.ExecuteAsync("update access.user_permissions set revoked_at = now() where permission = 'standard-mcqs:review:all'");

        Assert.That(await ToolNamesAsync(Coordinator), Has.None.AnyOf(McqTools));
        foreach (var tool in McqTools)
        {
            Assert.That(await RefusalAsync(Coordinator, tool), Is.EqualTo("Unknown tool: " + tool));
        }
    }

    // The one exception to a reviewer's reach: up to 2 translations in use of the same subject as an MCQ assigned to them, for the wording.
    [Test]
    public async Task TC_REP_R206_02_a_reviewer_gets_at_most_2_translations_in_use_and_only_of_the_subject_of_an_assigned_MCQ()
    {
        await McqDraftWorldAsync();
        await ScreenedAsync(HttpMethod.Put, "/standard-mcqs/terms", """{"language":"gu","kind":"subject","english":"Other","text":"બીજી"}""");

        async Task<int> TranslatedAsync(string tail, string name, bool approve, string subject = "Book")
        {
            var id = await LessonAsync(tail, subject: subject);
            await ScreenedAsync(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", GuText(0).Replace("એક", name, StringComparison.Ordinal));
            if (approve)
            {
                await ScreenedAsync(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/gu/approve", """{"version":1}""");
            }

            return id;
        }

        await TranslatedAsync("T-01", "draft only", approve: false);
        await TranslatedAsync("T-02", "other subject", approve: true, subject: "Other");
        await TranslatedAsync("T-03", "in use 1", approve: true);
        await TranslatedAsync("T-04", "in use 2", approve: true);
        await TranslatedAsync("T-05", "in use 3", approve: true);
        var mine = await LessonAsync("T-06");
        await GiveAsync(Coordinator, "standard-mcqs:review:all");
        allowing[Coordinator] = Consent;

        var nothing = await AnswerAsync(Coordinator, FindMcqsTool, """{"language":"gu"}""");
        await ScreenedAsync(HttpMethod.Post, "/standard-mcqs/assign", $$"""{"language":"gu","ids":[{{mine}}],"token":{{Coordinator}}}""");
        var found = await AnswerAsync(Coordinator, FindMcqsTool, """{"language":"gu"}""");

        Assert.That(nothing["mcqs"]!.AsArray(), Is.Empty);
        Assert.That(found["mcqs"]!.AsArray().Select(m => (int)m!["id"]!), Is.EqualTo((int[])[mine]));
        Assert.That(found["mcqs"]![0]!["examples"]!.AsArray().Select(e => (string)e!["name"]!), Is.EqualTo((string[])["in use 1", "in use 2"]));
    }

    [Test]
    public async Task TC_REP_R207_01_TC_MCQT_R11_04_a_person_without_reports_has_the_two_tools_only_and_neither_right_cannot_connect()
    {
        await McqDraftWorldAsync();
        await GiveAsync(Ann, "standard-mcqs:review:all");
        allowing[Ann] = Consent;

        Assert.That(await ToolNamesAsync(Ann), Is.EquivalentTo(McqTools));
        foreach (var tool in (string[])["list_reports", "find_mcqs", "student_attendance", "find_people", "find_classes"])
        {
            Assert.That(await RefusalAsync(Ann, tool), Is.EqualTo("Unknown tool: " + tool));
        }

        using var client = connector.CreateClient(new() { AllowAutoRedirect = false });
        using var refused = await AllowAsync(client, Bea, await AskAsync(client), Consent);
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task TC_REP_R204_01_TC_MCQT_R11_05_without_the_box_there_is_no_MCQ_tool()
    {
        await McqDraftWorldAsync();
        allowing.Remove(Super);
        await GiveAsync(Ann, "standard-mcqs:review:all");

        Assert.That(await ToolNamesAsync(Super), Has.None.AnyOf(McqTools));
        Assert.That(await RefusalAsync(Super, FindMcqsTool, """{"language":"gu"}"""), Is.EqualTo("Unknown tool: " + FindMcqsTool));
        // Without reports and without the box there is nothing to list.
        Assert.That(await ToolNamesAsync(Ann), Is.Empty);
    }

    [Test]
    public async Task The_Allow_page_offers_the_MCQ_box_to_whoever_holds_an_MCQ_permission()
    {
        await McqDraftWorldAsync();
        await GiveAsync(Ann, "standard-mcqs:review:all");
        using var client = connector.CreateClient(new() { AllowAutoRedirect = false });

        async Task<(bool Mcqs, bool Reports)> OfferedAsync(int person)
        {
            using var asked = new HttpRequestMessage(HttpMethod.Get, $"/connected-apps/requests/{await AskAsync(client)}");
            foreach (var (name, value) in TestApi.SignedInAs("uid-" + person, MembershipTestKit.EmailOf(person)))
            {
                asked.Headers.Add(name, value);
            }

            using var reply = await client.SendAsync(asked);
            var body = await reply.Content.ReadAsStringAsync();
            Assert.That(reply.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
            var answer = JsonNode.Parse(body)!;
            return ((bool)answer["mcqs"]!, (bool)answer["reports"]!);
        }

        Assert.That(await OfferedAsync(Super), Is.EqualTo((true, true)));
        Assert.That(await OfferedAsync(GentsAdmin), Is.EqualTo((false, true)));
        Assert.That(await OfferedAsync(Ann), Is.EqualTo((true, false)));
    }
}
