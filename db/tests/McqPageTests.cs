using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NUnit.Framework;
using Tsr.Assessment.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// The MCQ page, release 1 (issue 648): moving today's standard MCQs in (MCQT-R16), and the routes that write, change, put in use,
/// keep the history and take pasted rows (MCQT-R9, R10, R14, R15). Synthetic rows only.
/// </summary>
[TestFixture]
public sealed class McqPageTests
{
    private const int Editor = 924001;
    private const int Nobody = 924002;
    private const string MoveDatabase = "mcq_move";
    private const string Stale = "Someone else saved this MCQ since you opened it. Open it again.";

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.user_permissions, platform.outbox, assessment.standard_mcq_questions, assessment.standard_mcqs, assessment.mcq_sets, "
            + "assessment.mcq_texts, assessment.mcq_text_history, assessment.mcq_assignments, assessment.mcq_terms, assessment.mcq_archive, assessment.spot_quiz_questions, assessment.spot_quizzes restart identity cascade");
        kit = new MembershipTestKit();
        await MembershipTestKit.AddMemberAsync(Editor, "Page Editor", "1");
        await MembershipTestKit.AddMemberAsync(Nobody, "Page Nobody", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_permissions (user_id, permission) select id, 'standard-mcqs:update:all' from identity.users where token = {Editor}");
        await TestDatabase.ExecuteAsync(
            "insert into assessment.mcq_terms (language, kind, english, text, changed_by, changed_at) "
            + "select l, k, e, e, 0, now() from (values ('ur'), ('gu')) a(l), (values ('topic', 'Aqaed'), ('subject', 'Book')) b(k, e)");
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    // ---------------------------------------------------------------- moving in

    private const string Oddities =
        """
        insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order, deleted_at) values
          ('EN-T-AA-01', 1, 2, 'Aqaed', 'Book', '1', 'One', 1, null),
          ('EN-T-AA-02', 1, 3, 'Aqaed', 'Book', '2', 'Two', 2, null),
          ('EN-T-AA-02', 1, 4, 'Aqaed', 'Book', '2', 'Two', 7, null),
          ('EN-T-AM-03', 1, 4, 'Aqaed', 'Book', '3', 'No questions', 3, null),
          ('EN-T-GONE', 1, 2, 'Aqaed', 'Book', '9', 'Gone', 9, now()),
          ('UR-T-AA-02', 2, 3, 'Aqaed', 'Kitab', '2', 'Do', 1, null),
          ('EN-T-AB-09', 2, 2, 'Aqaed', 'Kitab', '9', 'Nau', 2, null),
          ('GU-T-AA-01', 3, 2, 'વિષય', 'પુસ્તક', '1', 'એક', 1, null),
          ('GU-T-AA-01', 3, 2, 'વિષય', 'પુસ્તક', '1', 'બે', 2, null);
        insert into assessment.standard_mcq_questions (mcq_code, question, answer, option1, option2, reason_option1, sort_order) values
          ('EN-T-AA-01', 'Q1', 'A1', 'b', 'c', 'why', 1), ('EN-T-AA-01', 'Q2', 'A2', '', null, null, 2),
          ('EN-T-AA-02', 'Q3', 'A3', 'b', null, null, 1),
          ('UR-T-AA-02', 'S3', 'J3', 'b', null, null, 1),
          ('EN-T-AB-09', 'S9', 'J9', 'b', null, null, 1),
          ('GU-T-AA-01', 'પ્ર1', 'જ1', 'b', null, null, 1), ('GU-T-AA-01', 'પ્ર2', 'જ2', 'b', null, null, 2);
        insert into assessment.spot_quizzes (class_id, topic, name, mcq_code, code, restrict_to_class, created_by) values
          (1, 'Aqaed', 'copy', 'EN-T-AB-09', 'movecopy1', 1, 1), (2, 'Aqaed', 'copy', 'EN-T-AA-01', 'movecopy2', 1, 1);
        """;

    private const string InUse =
        """
        select (select json_agg(row_to_json(m) order by m.id) from assessment.standard_mcqs m) as mcqs,
               (select json_agg(row_to_json(q) order by q.id) from assessment.standard_mcq_questions q) as questions
        """;

    [Test]
    public async Task TC_MCQT_R16_01_Today_s_MCQs_move_in_and_the_rows_in_use_keep_their_text()
    {
        var owner = await FreshDatabaseBeforeThePageAsync();
        await RunAsync(owner, Oddities);
        var before = await TextAsync(owner, $"select replace(row_to_json(q)::text, 'EN-T-AB-09', 'UR-T-AB-09') from ({InUse}) q");

        await MigrateAsync(owner, null);

        Assert.That(await TextAsync(owner, $"select row_to_json(q)::text from ({InUse}) q"), Is.EqualTo(before), "only the one code changes");
        Assert.That(
            await TextAsync(owner, "select string_agg(code_tail || ' ' || levels::text, ';' order by code_tail) from assessment.mcq_sets"),
            Is.EqualTo("T-AA-01 {2};T-AA-02 {3,4};T-AB-09 {2};T-AM-03 {4}"));
        Assert.That(
            await TextAsync(owner, "select string_agg(code || ' ' || language || ' ' || state || ' ' || jsonb_array_length(questions), ';' order by code) from assessment.mcq_texts"),
            Is.EqualTo("EN-T-AA-01 en in_use 2;EN-T-AA-02 en in_use 1;EN-T-AM-03 en in_use 0;UR-T-AA-02 ur in_use 1;UR-T-AB-09 ur in_use 1"));
        Assert.That(
            await TextAsync(owner, "select questions::text from assessment.mcq_texts where code = 'EN-T-AA-01'"),
            Does.Contain("\"question\": \"Q1\"").And.Contain("\"reason1\": \"why\"").And.Contain("\"option2\": \"c\""));
        Assert.That(
            await TextAsync(owner, "select code || ' ' || jsonb_array_length(headings) || ' ' || jsonb_array_length(questions) || ' ' || coalesce(archived_at::text, 'in use') from assessment.mcq_archive"),
            Is.EqualTo("GU-T-AA-01 2 2 in use"));
        Assert.That(
            await TextAsync(owner, "select string_agg(mcq_code, ';' order by class_id) from assessment.spot_quizzes"),
            Is.EqualTo("UR-T-AB-09;EN-T-AA-01"));
    }

    [Test]
    public async Task The_move_works_on_a_database_without_the_oddities()
    {
        var owner = await FreshDatabaseBeforeThePageAsync();
        await RunAsync(
            owner,
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name) values ('UR-T-1', 2, 3, 't', 's', '1', 'n')");

        await MigrateAsync(owner, null);

        Assert.That(await TextAsync(owner, "select string_agg(code, ';') from assessment.mcq_texts"), Is.EqualTo("UR-T-1"));
    }

    private static async Task<string> FreshDatabaseBeforeThePageAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await TestDatabase.ExecuteAsync($"drop database if exists {MoveDatabase} with (force)");
        await TestDatabase.ExecuteAsync($"create database {MoveDatabase}");
        var owner = new NpgsqlConnectionStringBuilder(TestDatabase.OwnerConnection) { Database = MoveDatabase }.ConnectionString;
        await TestDatabase.MigrateAsProductionAsync(owner);
        await MigrateAsync(owner, "CompetitionWinnerPrizeLabel");
        return owner;
    }

    private static async Task MigrateAsync(string connection, string? target)
    {
        var builder = new DbContextOptionsBuilder<AssessmentContext>();
        builder.UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AssessmentContext.SchemaName));
        await using var context = new AssessmentContext(builder.Options);
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private static async Task RunAsync(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> TextAsync(string connection, string sql)
    {
        await using var open = new NpgsqlConnection(connection);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(sql, open);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    // ---------------------------------------------------------------- the routes

    private const string Question = """{"question":"Q1","answer":"A1","option1":"b","option2":"c","option3":null,"reason1":"why","reason2":null,"reason3":null}""";

    private static string NewLesson(string code = "EN-T-AA-01", string levels = "[3,4]", string question = Question) =>
        $$"""{"code":"{{code}}","levels":{{levels}},"topic":"Aqaed","subject":"Book","lesson":"1","name":"One","questions":[{{question}}]}""";

    private static string Text(int version, string name = "One", string questions = Question) =>
        $$"""{"version":{{version}},"topic":"Aqaed","subject":"Book","lesson":"1","name":"{{name}}","questions":[{{questions}}]}""";

    private static T[] Of<T>(params T[] items) => items;

    private Task<MembershipTestKit.Reply> Send(HttpMethod method, string path, string? json = null, int caller = Editor) => kit.SendAsync(caller, method, path, json);

    private async Task<int> CreateAsync(string code = "EN-T-AA-01")
    {
        var reply = await Send(HttpMethod.Post, "/standard-mcqs/sets", NewLesson(code));
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        return JsonNode.Parse(reply.Body)!["id"]!.GetValue<int>();
    }

    private static Task<long> CountAsync(string table, string where = "true") => MembershipTestKit.CountAsync(table, where);

    private static void Refused(MembershipTestKit.Reply reply, HttpStatusCode status, string detail)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(JsonNode.Parse(reply.Body)!["detail"]!.GetValue<string>(), Is.EqualTo(detail));
    }

    [TestCase("GET", "/standard-mcqs/sets")]
    [TestCase("GET", "/standard-mcqs/sets/1")]
    [TestCase("POST", "/standard-mcqs/sets")]
    [TestCase("PUT", "/standard-mcqs/sets/1/texts/en")]
    [TestCase("POST", "/standard-mcqs/sets/1/texts/en/approve")]
    [TestCase("GET", "/standard-mcqs/sets/1/texts/en/history")]
    [TestCase("POST", "/standard-mcqs/sets/1/texts/en/withdraw")]
    [TestCase("POST", "/standard-mcqs/paste")]
    public async Task TC_MCQT_R9_02_Without_the_permission_every_route_is_refused(string method, string path)
    {
        var reply = await Send(new HttpMethod(method), path, method == "GET" ? null : "{}", Nobody);
        var unsigned = await kit.SendUnsignedAsync(new HttpMethod(method), path);

        Refused(reply, HttpStatusCode.Forbidden, "You do not have permission to do that");
        Assert.That(unsigned.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task TC_MCQT_R12_01_A_new_lesson_reaches_the_tables_in_use_only_when_it_is_approved()
    {
        var id = await CreateAsync();
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.Zero);

        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("assessment.standard_mcqs", "code = 'EN-T-AA-01' and language_id = 1 and level_id in (3, 4) and topic = 'Aqaed' and name = 'One'"), Is.EqualTo(2));
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "mcq_code = 'EN-T-AA-01' and question = 'Q1' and answer = 'A1' and option2 = 'c' and reason_option1 = 'why'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_texts", $"state = 'in_use' and approved_by = {Editor} and approved_at is not null"), Is.EqualTo(1));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'assessment.standard_mcqs_updated'"), Is.EqualTo(2));
    }

    [Test]
    public async Task TC_MCQT_R6_01_Approving_again_keeps_the_row_in_use_and_a_class_s_copy()
    {
        var id = await CreateAsync();
        await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");
        var rowId = await TestDatabase.ScalarAsync<int>("select id from assessment.standard_mcqs where level_id = 3", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (id, class_id, topic, name, mcq_code, code, restrict_to_class, created_by) values (1, 1, 'Aqaed', 'copy', 'EN-T-AA-01', 'keepcopy1', 1, 1); "
            + "insert into assessment.spot_quiz_questions (spot_quiz_id, question, option1, answer) values (1, 'Q1', 'A1', 1)");

        var changed = Question.Replace("Q1", "Q1 changed", StringComparison.Ordinal);
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "Two", changed));
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "question = 'Q1'"), Is.EqualTo(1), "a draft changes nothing in use");
        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":2}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("assessment.standard_mcqs", $"id = {rowId} and name = 'Two'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.EqualTo(2));
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "question = 'Q1 changed'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.standard_mcq_questions"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.spot_quiz_questions", "question = 'Q1'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_MCQT_R14_01_Every_save_and_approval_has_who_when_and_the_text_before_and_an_old_version_changes_nothing()
    {
        var id = await CreateAsync();
        var saved = await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "Two"));
        var stale = await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "Three"));
        var staleApproval = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");
        await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":2}""");

        var history = await Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}/texts/en/history");

        Assert.That(saved.Body, Is.EqualTo("""{"version":2,"state":"draft"}"""));
        Refused(stale, HttpStatusCode.Conflict, Stale);
        Refused(staleApproval, HttpStatusCode.Conflict, Stale);
        var entries = JsonNode.Parse(history.Body)!["history"]!.AsArray();
        Assert.That(entries.Select(e => e!["action"]!.GetValue<string>()), Is.EqualTo(Of("approved", "saved", "saved")));
        Assert.That(entries.Select(e => e!["by"]!.GetValue<string>()), Is.All.EqualTo("Page Editor"));
        Assert.That(entries[1]!["before"]!["name"]!.GetValue<string>(), Is.EqualTo("One"));
        Assert.That(entries[2]!["before"], Is.Null);
        Assert.That(entries[0]!["at"]!.GetValue<string>(), Is.Not.Empty);
    }

    [Test]
    public async Task A_translation_gets_the_code_of_the_server_and_the_three_texts_are_read_together()
    {
        var id = await CreateAsync();

        var saved = await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", Text(0, "એક"));
        var read = await Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}");

        Assert.That(saved.Status, Is.EqualTo(HttpStatusCode.OK), saved.Body);
        var set = JsonNode.Parse(read.Body)!;
        Assert.That(set["code"]!.GetValue<string>(), Is.EqualTo("T-AA-01"));
        Assert.That(set["texts"]!.AsArray().Select(t => t!["code"]!.GetValue<string>()), Is.EqualTo(Of("EN-T-AA-01", "GU-T-AA-01")));
        Assert.That(set["texts"]![1]!["name"]!.GetValue<string>(), Is.EqualTo("એક"));
        Assert.That(set["texts"]![0]!["questions"]![0]!["answer"]!.GetValue<string>(), Is.EqualTo("A1"));
        Assert.That(await CountAsync("assessment.mcq_texts", "language = 'gu' and english_version = 1"), Is.EqualTo(1));
    }

    [Test]
    public async Task What_cannot_be_saved_is_refused_by_name()
    {
        var id = await CreateAsync();

        Refused(await Send(HttpMethod.Post, "/standard-mcqs/sets", NewLesson("ur-t-aa-01")), HttpStatusCode.Conflict, "A lesson with this code already exists");
        Refused(await Send(HttpMethod.Post, "/standard-mcqs/sets", NewLesson("EN-T-2", "[1]")), HttpStatusCode.UnprocessableEntity, "Choose at least one level");
        Refused(await Send(HttpMethod.Post, "/standard-mcqs/sets", NewLesson(" ")), HttpStatusCode.UnprocessableEntity, "The code is empty");
        Refused(
            await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, new string('n', 101))),
            HttpStatusCode.UnprocessableEntity,
            "The name is longer than 100 characters");
        Refused(await Send(HttpMethod.Put, "/standard-mcqs/sets/999/texts/en", Text(0)), HttpStatusCode.NotFound, "Standard MCQ not found");
        Refused(await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/fr", Text(0)), HttpStatusCode.NotFound, "Standard MCQ not found");
        Refused(await Send(HttpMethod.Get, "/standard-mcqs/sets/999"), HttpStatusCode.NotFound, "Standard MCQ not found");
        Refused(await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/ur/approve", """{"version":1}"""), HttpStatusCode.NotFound, "Standard MCQ not found");
        Assert.That(await CountAsync("assessment.mcq_text_history"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_half_written_text_is_kept_but_not_put_in_use()
    {
        var id = await CreateAsync();
        var half = Question.Replace("\"answer\":\"A1\"", "\"answer\":\"\"", StringComparison.Ordinal);

        var saved = await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "One", half));
        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":2}""");

        Assert.That(saved.Status, Is.EqualTo(HttpStatusCode.OK), saved.Body);
        Refused(reply, HttpStatusCode.UnprocessableEntity, "Question 1: The right answer is empty");
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.Zero);
    }

    [Test]
    public async Task The_list_filters_and_searches_and_says_the_state_in_each_language()
    {
        var id = await CreateAsync();
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/ur", Text(0, "Ek"));
        await Send(HttpMethod.Post, "/standard-mcqs/sets", NewLesson("EN-T-AA-02", "[2]", Question.Replace("Q1", "Needle", StringComparison.Ordinal)));

        async Task<string> CodesAsync(string query) => string.Join(
            ',', JsonNode.Parse((await Send(HttpMethod.Get, "/standard-mcqs/sets" + query)).Body)!["sets"]!.AsArray().Select(s => s!["code"]!.GetValue<string>()));

        var all = JsonNode.Parse((await Send(HttpMethod.Get, "/standard-mcqs/sets")).Body)!;
        Assert.That(await CodesAsync(string.Empty), Is.EqualTo("T-AA-01,T-AA-02"));
        Assert.That(all["sets"]![0]!["en"]!.GetValue<string>(), Is.EqualTo("draft"));
        Assert.That(all["sets"]![0]!["ur"]!.GetValue<string>(), Is.EqualTo("draft"));
        Assert.That(all["sets"]![0]!["gu"], Is.Null);
        Assert.That(all["sets"]![0]!["questionCount"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(all["levels"]!.AsArray().Select(l => l!["name"]!.GetValue<string>()), Is.EqualTo(Of("Abuzar", "Miqdad", "Ammar")));
        Assert.That(all["books"]![0]!["subject"]!.GetValue<string>(), Is.EqualTo("Book"));
        Assert.That(await CodesAsync("?level=2"), Is.EqualTo("T-AA-02"));
        Assert.That(await CodesAsync("?q=needle"), Is.EqualTo("T-AA-02"));
        Assert.That(await CodesAsync("?q=aa-01"), Is.EqualTo("T-AA-01"));
        Assert.That(await CodesAsync("?q=question"), Is.Empty);
        Assert.That(await CodesAsync("?topic=Aqaed&subject=Book"), Is.EqualTo("T-AA-01,T-AA-02"));
        Assert.That(await CodesAsync("?subject=Other"), Is.Empty);
    }

    [Test]
    public async Task Approving_is_refused_while_another_update_holds_the_lock()
    {
        var id = await CreateAsync();
        await using var blocker = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await blocker.OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using var take = new NpgsqlCommand("select pg_advisory_xact_lock(5001)", blocker);
        await take.ExecuteNonQueryAsync();

        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");

        Refused(reply, HttpStatusCode.Conflict, "An update is already running. Try again in a minute.");
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.Zero);
    }

    private static string Paste(string text, bool preview, string language = "en", int level = 2, params (string Code, int Version)[] versions) =>
        new JsonObject
        {
            ["language"] = language,
            ["level"] = level,
            ["text"] = text,
            ["preview"] = preview,
            ["versions"] = new JsonObject(versions.Select(v => KeyValuePair.Create(v.Code, (JsonNode?)JsonValue.Create(v.Version)))),
        }.ToJsonString();

    private static string Row(string code, string question, string lesson = "1") => $"{code}\tAqaed\tBook\t{lesson}\tOne\t{question}\tA1\tb\tc\t\twhy";

    [Test]
    public async Task TC_MCQT_R15_02_A_preview_shows_what_would_change_and_saves_nothing()
    {
        await CreateAsync();
        var text = Row("EN-T-AA-01", "Q1") + "\n" + Row("EN-T-AA-05", "\"two\nlines\"", "5") + "\n" + Row("EN-T-AA-06", string.Empty, "6");

        var reply = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: true, level: 3));
        var refused = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: false, level: 3));

        var body = JsonNode.Parse(reply.Body)!;
        Assert.That(body["saved"]!.GetValue<bool>(), Is.False);
        Assert.That(body["lessons"]!.AsArray().Select(l => l!["code"]!.GetValue<string>() + " " + l["change"]!.GetValue<string>()),
            Is.EqualTo(Of("EN-T-AA-01 same", "EN-T-AA-05 new", "EN-T-AA-06 new")));
        Assert.That(body["faults"]![0]!["row"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(body["faults"]![0]!["fault"]!.GetValue<string>(), Is.EqualTo("The question is empty"));
        Refused(refused, HttpStatusCode.UnprocessableEntity, "Row 3: The question is empty");
        Assert.That(await CountAsync("assessment.mcq_sets"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_text_history"), Is.EqualTo(1));
    }

    [Test]
    public async Task Pasted_rows_are_saved_as_drafts_and_add_the_level_chosen()
    {
        await CreateAsync();
        var text = Row("EN-T-AA-01", "Q1 changed") + "\n" + Row("EN-T-AA-05", "Q5", "5");

        var reply = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: false, versions: ("EN-T-AA-01", 1)));
        var again = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: false, versions: [("EN-T-AA-01", 2), ("EN-T-AA-05", 1)]));

        Assert.That(JsonNode.Parse(reply.Body)!["saved"]!.GetValue<bool>(), Is.True, reply.Body);
        Assert.That(JsonNode.Parse(again.Body)!["lessons"]!.AsArray().Select(l => l!["change"]!.GetValue<string>()), Is.EqualTo(Of("same", "same")));
        Assert.That(await CountAsync("assessment.mcq_sets", "code_tail = 'T-AA-01' and levels = '{2,3,4}'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_sets", "code_tail = 'T-AA-05' and levels = '{2}'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_texts", "state = 'draft'"), Is.EqualTo(2));
        Assert.That(await CountAsync("assessment.mcq_texts", "code = 'EN-T-AA-01' and version = 2 and questions->0->>'question' = 'Q1 changed'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_text_history"), Is.EqualTo(4));
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.Zero);
    }

    [Test]
    public async Task A_paste_needs_a_language_and_a_level()
    {
        Refused(await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste("x", true, "fr")), HttpStatusCode.UnprocessableEntity, "Choose a language");
        Refused(await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste("x", true, level: 9)), HttpStatusCode.UnprocessableEntity, "Choose a level");
    }

    [Test]
    public async Task A_preview_names_the_level_a_lesson_would_get_and_the_questions_it_has_and_the_save_records_the_level()
    {
        var id = await CreateAsync();
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "One", Question + "," + Question + "," + Question));
        var text = Row("EN-T-AA-01", "Q1") + "\n" + Row("EN-T-AA-05", "Q5", "5");

        var preview = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: true));
        var saved = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: false, versions: ("EN-T-AA-01", 2)));
        var history = await Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}/texts/en/history");

        var lessons = JsonNode.Parse(preview.Body)!["lessons"]!;
        Assert.That(lessons[0]!["addsLevel"]!.GetValue<string>(), Is.EqualTo("Abuzar"));
        Assert.That(lessons[0]!["questionsNow"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(lessons[0]!["questions"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(lessons[0]!["version"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(lessons[1]!["addsLevel"], Is.Null, "a new lesson has no level to add to");
        Assert.That(lessons[1]!["questionsNow"], Is.Null);
        Assert.That(lessons[1]!["version"]!.GetValue<int>(), Is.Zero);
        Assert.That(saved.Status, Is.EqualTo(HttpStatusCode.OK), saved.Body);
        Assert.That(
            JsonNode.Parse(history.Body)!["history"]!.AsArray().Select(e => e!["action"]!.GetValue<string>()),
            Is.EqualTo(Of("saved", "level:Abuzar", "saved", "saved")));
    }

    [Test]
    public async Task A_paste_saved_after_someone_else_saved_one_of_its_lessons_saves_nothing()
    {
        var id = await CreateAsync();
        var text = Row("EN-T-AA-05", "Q5", "5") + "\n" + Row("EN-T-AA-01", "Q1 pasted");
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "Theirs"));

        var reply = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(text, preview: false, versions: ("EN-T-AA-01", 1)));

        Refused(reply, HttpStatusCode.Conflict, Stale);
        Assert.That(await CountAsync("assessment.mcq_sets"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_sets", "levels = '{3,4}'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_texts", "name = 'Theirs' and version = 2"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_text_history"), Is.EqualTo(2));
    }

    [Test]
    public async Task A_preview_waits_for_no_one_who_holds_a_lesson()
    {
        await CreateAsync();
        await using var blocker = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await blocker.OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using var take = new NpgsqlCommand("select id from assessment.mcq_sets for update", blocker);
        await take.ExecuteNonQueryAsync();

        var reply = Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(Row("EN-T-AA-01", "Q1"), preview: true));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = await Task.WhenAny(reply, Task.Delay(Timeout.Infinite, limit.Token));
        await limit.CancelAsync();
        await transaction.RollbackAsync();

        Assert.That(first, Is.SameAs(reply));
        Assert.That((await reply).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_paste_has_at_most_500_lessons()
    {
        string Rows(int count) => string.Join('\n', Enumerable.Range(1, count).Select(n => Row($"EN-T-{n}", "Q", n.ToString(System.Globalization.CultureInfo.InvariantCulture))));

        var most = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(Rows(500), preview: true));
        var over = await Send(HttpMethod.Post, "/standard-mcqs/paste", Paste(Rows(501), preview: false));

        Assert.That(most.Status, Is.EqualTo(HttpStatusCode.OK), most.Body);
        Refused(over, HttpStatusCode.UnprocessableEntity, "A paste can have at most 500 lessons. Paste fewer rows at a time.");
        Assert.That(await CountAsync("assessment.mcq_sets"), Is.Zero);
    }

    [Test]
    public async Task A_text_whose_code_an_old_Gujarati_MCQ_still_has_is_saved_but_not_put_in_use()
    {
        var id = await CreateAsync();
        await ApproveAsync(id, "en", 1);
        await TestDatabase.ExecuteAsync("insert into assessment.mcq_archive (code, level_id, headings, questions) values ('gu-t-aa-01', 2, '[]', '[]')");

        var saved = await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", Text(0));
        var refused = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/gu/approve", """{"version":1}""");
        var inUseBefore = await CountAsync("assessment.standard_mcqs", "language_id = 3");
        await TestDatabase.ExecuteAsync("update assessment.mcq_archive set archived_at = now()");
        var approved = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/gu/approve", """{"version":1}""");

        Assert.That(saved.Status, Is.EqualTo(HttpStatusCode.OK), saved.Body);
        Refused(refused, HttpStatusCode.Conflict, "An older Gujarati MCQ has this code. It can be put in use when the older ones are archived.");
        Assert.That(inUseBefore, Is.Zero);
        Assert.That(approved.Status, Is.EqualTo(HttpStatusCode.OK), approved.Body);
    }

    [Test]
    public async Task A_text_without_questions_is_not_put_in_use()
    {
        var id = await CreateAsync();
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "One", string.Empty));

        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":2}""");

        Refused(reply, HttpStatusCode.UnprocessableEntity, "Add a question before putting it in use.");
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.Zero);
    }

    [Test]
    public async Task Putting_in_use_leaves_deleted_rows_as_they_are()
    {
        var id = await CreateAsync();
        await TestDatabase.ExecuteAsync(
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, deleted_at) values "
            + "('EN-T-AA-01', 1, 2, 'Old', 's', '1', 'gone', now()), ('EN-T-AA-01', 1, 3, 'Old', 's', '1', 'gone', now()); "
            + "insert into assessment.standard_mcq_questions (mcq_code, question, answer, option1, deleted_at) values ('EN-T-AA-01', 'Gone', 'a', 'b', now())");

        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("assessment.standard_mcqs", "deleted_at is not null and name = 'gone' and topic = 'Old'"), Is.EqualTo(2));
        Assert.That(await CountAsync("assessment.standard_mcqs", "deleted_at is null and name = 'One' and level_id in (3, 4)"), Is.EqualTo(2));
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.EqualTo(4));
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "question = 'Gone' and deleted_at is not null"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "question = 'Q1'"), Is.EqualTo(1));
    }

    private const string NotInUse = "This MCQ is not in use.";

    private Task<MembershipTestKit.Reply> Withdraw(int id, string language, int version) =>
        Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/{language}/withdraw", $$"""{"version":{{version}}}""");

    private async Task<bool> InUseAsync(int id, string language) =>
        JsonNode.Parse((await Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}")).Body)!["texts"]!.AsArray()
            .Single(t => t!["language"]!.GetValue<string>() == language)!["inUse"]!.GetValue<bool>();

    private async Task ApproveAsync(int id, string language, int version)
    {
        var reply = await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/{language}/approve", $$"""{"version":{{version}}}""");
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [Test]
    public async Task TC_MCQT_R22_01_A_text_taken_out_of_use_is_offered_to_no_class_and_nothing_else_changes()
    {
        var id = await CreateAsync();
        await ApproveAsync(id, "en", 1);
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/ur", Text(0, "Ek"));
        await ApproveAsync(id, "ur", 1);
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (id, class_id, topic, name, mcq_code, code, restrict_to_class, created_by) values (1, 1, 'Aqaed', 'copy', 'EN-T-AA-01', 'keepcopy1', 1, 1); "
            + "insert into assessment.spot_quiz_questions (spot_quiz_id, question, option1, answer) values (1, 'Q1', 'A1', 1); truncate platform.outbox");

        var stale = await Withdraw(id, "en", 9);
        var reply = await Withdraw(id, "en", 1);
        var again = await Withdraw(id, "en", 1);

        Refused(stale, HttpStatusCode.Conflict, Stale);
        Assert.That(reply.Body, Is.EqualTo("""{"version":1,"state":"draft"}"""));
        Refused(again, HttpStatusCode.Conflict, NotInUse);
        Assert.That(await CountAsync("assessment.standard_mcqs", "language_id = 1"), Is.Zero);
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "mcq_code = 'EN-T-AA-01'"), Is.Zero);
        Assert.That(await CountAsync("assessment.standard_mcqs", "language_id = 2"), Is.EqualTo(2), "the other language stays in use");
        Assert.That(await CountAsync("assessment.standard_mcq_questions", "mcq_code = 'UR-T-AA-01'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.spot_quizzes", "mcq_code = 'EN-T-AA-01'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.spot_quiz_questions"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_texts", "language = 'en' and state = 'draft'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.mcq_text_history", $"action = 'withdrawn' and language = 'en' and by_token = {Editor} and at is not null"), Is.EqualTo(1));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'assessment.standard_mcqs_updated'"), Is.EqualTo(2));
        Assert.That(await InUseAsync(id, "en"), Is.False);
        Assert.That(await InUseAsync(id, "ur"), Is.True);

        await ApproveAsync(id, "en", 1);
        Assert.That(await CountAsync("assessment.standard_mcqs", "language_id = 1"), Is.EqualTo(2));
    }

    [Test]
    public async Task A_text_edited_after_it_was_put_in_use_can_still_be_taken_out_of_use()
    {
        var id = await CreateAsync();
        await ApproveAsync(id, "en", 1);
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", Text(1, "Two"));
        Assert.That(await InUseAsync(id, "en"), Is.True, "the older wording is still offered");

        var reply = await Withdraw(id, "en", 2);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("assessment.standard_mcqs"), Is.Zero);
        Assert.That(await CountAsync("assessment.mcq_texts", "name = 'Two' and state = 'draft' and version = 2"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_text_never_put_in_use_does_not_take_an_old_Gujarati_MCQ_of_its_code_out_of_use()
    {
        var id = await CreateAsync();
        await Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", Text(0));
        await TestDatabase.ExecuteAsync(
            "insert into assessment.mcq_archive (code, level_id, headings, questions) values ('GU-T-AA-01', 2, '[]', '[]'); "
            + "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name) values ('GU-T-AA-01', 3, 2, 't', 's', '1', 'old'); "
            + "insert into assessment.standard_mcq_questions (mcq_code, question, answer, option1) values ('GU-T-AA-01', 'q', 'a', 'b')");

        Assert.That(await InUseAsync(id, "gu"), Is.False);
        Refused(await Withdraw(id, "gu", 1), HttpStatusCode.Conflict, NotInUse);
        Assert.That(await CountAsync("assessment.standard_mcqs", "name = 'old'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.standard_mcq_questions"), Is.EqualTo(1));
    }

    [Test]
    public async Task Taking_out_of_use_keeps_the_questions_another_language_has_under_the_same_code()
    {
        var id = await CreateAsync();
        await ApproveAsync(id, "en", 1);
        await TestDatabase.ExecuteAsync(
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name) values ('EN-T-AA-01', 3, 2, 't', 's', '1', 'shared')");

        var reply = await Withdraw(id, "en", 1);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("assessment.standard_mcqs", "name = 'shared'"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.standard_mcq_questions"), Is.EqualTo(1));
    }

    [TestCase("topic=%00")]
    [TestCase("subject=%00")]
    public async Task A_null_character_in_a_filter_is_dropped(string query)
    {
        await CreateAsync();

        var reply = await Send(HttpMethod.Get, "/standard-mcqs/sets?" + query);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [TestCase("GET", "/standard-mcqs/sources")]
    [TestCase("POST", "/standard-mcqs/update")]
    public async Task TC_MCQT_R16_02_The_sheet_routes_are_gone_and_change_nothing(string method, string path)
    {
        var reply = await Send(new HttpMethod(method), path, method == "GET" ? null : """{"languages":[1],"levels":[1]}""");

        Refused(reply, HttpStatusCode.Gone, "Standard MCQs are now kept in TSR, on the Standard MCQs page.");
        Assert.That((await kit.SendUnsignedAsync(new HttpMethod(method), path)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
