using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NUnit.Framework;
using Tsr.Assessment.Api;

namespace Tsr.Db.Tests;

/// <summary>The MCQ page, release 2 (issue 648): the agreed names of topics and subjects and the words beside them (MCQT-R2, R8). Synthetic rows only.</summary>
[TestFixture]
public sealed class McqTermsTests
{
    private const string MoveDatabase = "mcq_terms_move";

    private McqWorld world = null!;

    [SetUp]
    public async Task SeedAsync() => world = await McqWorld.CreateAsync();

    [TearDown]
    public void Stop() => world.Dispose();

    private static Task<string> NamesAsync(string table, string where) => TestDatabase.ScalarAsync<string>(
        $"select coalesce(string_agg(distinct topic::text || '/' || subject::text, ';'), '') from assessment.{table} where {where}", TestDatabase.OwnerConnection);

    [Test]
    public async Task TC_MCQT_R2_02_A_translation_takes_the_topic_and_subject_of_the_terms()
    {
        var id = await world.CreateAsync("T-01");
        await world.ApproveAsync(id, "en", 1);
        await world.TermAsync("gu", "topic", "Aqaed", "અકાએદ");

        McqWorld.Ok(await world.Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", McqWorld.Text(0, subject: "Anything")));

        Assert.That(await NamesAsync("mcq_texts", $"set_id = {id} and language = 'gu'"), Is.EqualTo("અકાએદ/Book"));
        const string NoName = "The subject Book has no Gujarati name yet. Add it under Terms.";
        McqWorld.Refused(await world.Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/gu/approve", """{"version":1}"""), HttpStatusCode.UnprocessableEntity, NoName);
        var read = McqWorld.Ok(await world.Send(HttpMethod.Get, $"/standard-mcqs/sets/{id}"));
        Assert.That(read["texts"]![1]!["faults"]!.ToJsonString(), Is.EqualTo($"[\"{NoName}\"]"));
        Assert.That(read["texts"]![0]!["faults"]!.AsArray(), Is.Empty);

        await world.TermAsync("gu", "subject", "Book", "કિતાબ");
        await world.ApproveAsync(id, "gu", 1);

        Assert.That(await NamesAsync("standard_mcqs", "language_id = 3"), Is.EqualTo("અકાએદ/કિતાબ"));
        Assert.That(await NamesAsync("mcq_texts", $"set_id = {id} and language = 'gu'"), Is.EqualTo("અકાએદ/કિતાબ"));
    }

    [Test]
    public async Task TC_MCQT_R8_02_Pasted_translations_have_the_topics_and_subjects_of_the_English_through_the_terms()
    {
        var id = await world.CreateAsync("T-01");
        await world.TermAsync("ur", "topic", "Aqaed", "Aqaid");
        await world.TermAsync("ur", "subject", "Book", "Kitab");
        var row = "UR-T-01\\tTyped topic\\tTyped subject\\t1\\tEk\\tSawal\\tJawab\\tb\\t\\t\\twajah\\t\\t";

        var pasted = McqWorld.Ok(await world.Send(HttpMethod.Post, "/standard-mcqs/paste", $$"""{"language":"ur","level":3,"preview":false,"versions":{"UR-T-01":0},"text":"{{row}}"}"""));

        Assert.That(pasted["lessons"]![0]!["subject"]!.GetValue<string>(), Is.EqualTo("Kitab"));
        Assert.That(await NamesAsync("mcq_texts", $"set_id = {id} and language = 'ur'"), Is.EqualTo("Aqaid/Kitab"));
    }

    [Test]
    public async Task TC_MCQT_R8_01_A_changed_name_reaches_every_translation_of_the_subject_and_no_class_copy()
    {
        await world.TermAsync("gu", "topic", "Aqaed", "અકાએદ");
        await world.TermAsync("gu", "subject", "Book", "જૂનું");
        var used = await world.CreateAsync("T-01");
        var drafted = await world.CreateAsync("T-02");
        await world.ApproveAsync(used, "en", 1);
        await world.ApproveAsync(drafted, "en", 1);
        McqWorld.Ok(await world.Send(HttpMethod.Put, $"/standard-mcqs/sets/{used}/texts/gu", McqWorld.Text(0)));
        McqWorld.Ok(await world.Send(HttpMethod.Put, $"/standard-mcqs/sets/{drafted}/texts/gu", McqWorld.Text(0)));
        await world.ApproveAsync(used, "gu", 1);
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (class_id, topic, name, mcq_code, code, restrict_to_class, created_by) values (1, 'જૂનું', 'copy', 'GU-T-01', 'termcopy1', 1, 1)");
        var events = await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'assessment.standard_mcqs_updated'");

        await world.TermAsync("gu", "subject", "book", "નવું");

        Assert.That(await NamesAsync("mcq_texts", "language = 'gu'"), Is.EqualTo("અકાએદ/નવું"));
        Assert.That(await NamesAsync("standard_mcqs", "language_id = 3"), Is.EqualTo("અકાએદ/નવું"));
        Assert.That(await NamesAsync("standard_mcqs", "language_id = 1"), Is.EqualTo("Aqaed/Book"));
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(topic::text, ';') from assessment.spot_quizzes", TestDatabase.OwnerConnection), Is.EqualTo("જૂનું"));
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                "select string_agg(set_id || ' ' || (before ->> 'subject'), ';' order by set_id) from assessment.mcq_text_history where action = 'renamed'", TestDatabase.OwnerConnection),
            Is.EqualTo($"{used} જૂનું;{drafted} જૂનું"));
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(state || ' ' || version, ';' order by set_id) from assessment.mcq_texts where language = 'gu'", TestDatabase.OwnerConnection),
            Is.EqualTo("in_use 1;draft 1"));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'assessment.standard_mcqs_updated'"), Is.EqualTo(events + 1));
    }

    [Test]
    public async Task The_terms_are_read_by_editors_and_reviewers_and_written_by_editors()
    {
        await world.TermAsync("gu", "word", "Imam", "ઇમામ");
        await world.TermAsync("gu", "subject", "Adl", "અદ્લ");

        var terms = McqWorld.Ok(await world.Send(HttpMethod.Get, "/standard-mcqs/terms?language=gu", caller: McqWorld.Reviewer))["terms"]!.AsArray();

        Assert.That(
            string.Join(';', terms.Select(t => $"{t!["kind"]} {t["english"]} {t["text"]}")),
            Is.EqualTo("subject Adl અદ્લ;word Imam ઇમામ"));
        const string Put = "/standard-mcqs/terms";
        McqWorld.Refused(
            await world.Send(HttpMethod.Put, Put, """{"language":"gu","kind":"word","english":"Imam","text":"x"}""", McqWorld.Reviewer), HttpStatusCode.NotFound, "Standard MCQ not found");
        McqWorld.Refused(
            await world.Send(HttpMethod.Get, Put + "?language=gu", caller: McqWorld.Nobody), HttpStatusCode.Forbidden, "You do not have permission to do that");
        McqWorld.Refused(await world.Send(HttpMethod.Get, Put + "?language=en"), HttpStatusCode.UnprocessableEntity, "Choose a language to be reviewed");
        McqWorld.Refused(
            await world.Send(HttpMethod.Put, Put, """{"language":"gu","kind":"other","english":"a","text":"b"}"""), HttpStatusCode.UnprocessableEntity, "Choose topic, subject or word");
        McqWorld.Refused(
            await world.Send(HttpMethod.Put, Put, """{"language":"gu","kind":"word","english":" ","text":"b"}"""), HttpStatusCode.UnprocessableEntity, "The English is empty");
        McqWorld.Refused(
            await world.Send(HttpMethod.Put, Put, """{"language":"gu","kind":"subject","english":"Adl","text":""}"""), HttpStatusCode.UnprocessableEntity, "The name is empty");

        McqWorld.Ok(await world.Send(HttpMethod.Put, Put, """{"language":"gu","kind":"word","english":"Imam","text":""}"""));

        Assert.That(await MembershipTestKit.CountAsync("assessment.mcq_terms", "language = 'gu'"), Is.EqualTo(1));
    }

    [Test]
    public async Task The_terms_start_from_the_Roman_Urdu_names_beside_the_English_ones()
    {
        NpgsqlConnection.ClearAllPools();
        await TestDatabase.ExecuteAsync($"drop database if exists {MoveDatabase} with (force)");
        await TestDatabase.ExecuteAsync($"create database {MoveDatabase}");
        var owner = new NpgsqlConnectionStringBuilder(TestDatabase.OwnerConnection) { Database = MoveDatabase }.ConnectionString;
        await TestDatabase.MigrateAsProductionAsync(owner);
        await MigrateAsync(owner, "McqAssignments");
        await RunAsync(
            owner,
            """
            insert into assessment.mcq_sets (code_tail, levels, sort_order) values ('1', '{2}', 1), ('2', '{2}', 2), ('3', '{2}', 3);
            insert into assessment.mcq_texts (set_id, language, code, topic, subject, lesson, name, questions, state, version, by_ai)
            select s.id, v.language, v.language || s.code_tail, v.topic, v.subject, '1', 'n', '[]', 'in_use', 1, false
            from assessment.mcq_sets s
            join (values ('1', 'en', 'Aqaed', 'Adl'), ('2', 'en', 'Aqaed', 'Adl'), ('3', 'en', 'Aqaed', 'Adl'),
                         ('1', 'ur', 'Aqaid', 'Adl ki kitab'), ('2', 'ur', 'Aqaid', 'Insaf'), ('3', 'ur', 'Aqaid', 'Insaf')) v(tail, language, topic, subject) on v.tail = s.code_tail
            """);

        await MigrateAsync(owner, null);

        await using var open = new NpgsqlConnection(owner);
        await open.OpenAsync();
        await using var command = new NpgsqlCommand(
            "select string_agg(language || ' ' || kind || ' ' || english || ' ' || text, ';' order by language desc, kind, english::text collate \"C\") from assessment.mcq_terms", open);
        Assert.That(
            await command.ExecuteScalarAsync(),
            Is.EqualTo("ur subject Adl Insaf;ur topic Aqaed Aqaid;gu topic Ahkam એહકામ;gu topic Aqaed અકાએદ;gu topic Arabic અરબી;gu topic Quran કુરઆન"));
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
}
