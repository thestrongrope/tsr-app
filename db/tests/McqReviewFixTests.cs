using System.Net;
using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Reviewing the standard MCQs: a renamed term and an English that is a draft, and what happens while a lock is held. Synthetic rows only.</summary>
public sealed class McqReviewFixTests
{
    private McqWorld world = null!;

    [SetUp]
    public async Task SeedAsync() => world = await McqWorld.CreateAsync();

    [TearDown]
    public void Stop() => world.Dispose();

    private static Task<string> SubjectsAsync(string table, string where) => TestDatabase.ScalarAsync<string>(
        $"select coalesce(string_agg(distinct subject::text, ';'), '') from assessment.{table} where {where}", TestDatabase.OwnerConnection)!;

    private async Task<int> TranslatedAsync(string tail)
    {
        await world.TermAsync("gu", "topic", "Aqaed", "અકાએદ");
        await world.TermAsync("gu", "subject", "Book", "કિતાબ");
        var id = await world.CreateAsync(tail);
        await world.ApproveAsync(id, "en", 1);
        McqWorld.Ok(await world.Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/gu", McqWorld.Text(0)));
        return id;
    }

    [Test]
    public async Task TC_MCQT_R8_01_A_heading_that_is_only_a_draft_renames_no_translation_and_the_one_in_use_still_does()
    {
        var id = await TranslatedAsync("T-01");
        await world.ApproveAsync(id, "gu", 1);
        McqWorld.Ok(await world.Send(HttpMethod.Put, $"/standard-mcqs/sets/{id}/texts/en", McqWorld.Text(1, subject: "Justice")));

        await world.TermAsync("gu", "subject", "Justice", "અદલ");

        Assert.That(await SubjectsAsync("mcq_texts", "language = 'gu'"), Is.EqualTo("કિતાબ"));
        Assert.That(await SubjectsAsync("standard_mcqs", "language_id = 3"), Is.EqualTo("કિતાબ"));

        await world.TermAsync("gu", "subject", "Book", "પુસ્તક");

        Assert.That(await SubjectsAsync("mcq_texts", "language = 'gu'"), Is.EqualTo("પુસ્તક"));
        Assert.That(await SubjectsAsync("standard_mcqs", "language_id = 3"), Is.EqualTo("પુસ્તક"));
    }

    [Test]
    public async Task TC_MCQT_R19_01_A_reviewer_whose_MCQ_is_given_away_while_putting_it_in_use_is_refused()
    {
        var id = await TranslatedAsync("T-01");
        McqWorld.Ok(await world.Send(HttpMethod.Post, "/standard-mcqs/assign", $$"""{"language":"gu","ids":[{{id}}],"token":{{McqWorld.Reviewer}}}"""));
        await using var holder = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await holder.OpenAsync();
        await using var hold = await holder.BeginTransactionAsync();
        await using (var locked = new NpgsqlCommand($"select id from assessment.mcq_sets where id = {id} for update", holder, hold))
        {
            await locked.ExecuteScalarAsync();
        }

        var approval = world.Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/gu/approve", """{"version":1}""", McqWorld.Reviewer);
        await WaitForALockAsync();
        await TestDatabase.ExecuteAsync($"update assessment.mcq_assignments set token = {McqWorld.Second} where set_id = {id}");
        await hold.CommitAsync();

        McqWorld.Refused(await approval, HttpStatusCode.NotFound, "Standard MCQ not found");
        Assert.That(await MembershipTestKit.CountAsync("assessment.standard_mcqs", "language_id = 3"), Is.Zero);
    }

    [Test]
    public async Task TC_MCQT_R17_01_Assigning_while_the_MCQs_are_being_put_in_use_is_told_to_try_again()
    {
        var id = await world.CreateAsync("T-01");
        await using var holder = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await holder.OpenAsync();
        await using var hold = await holder.BeginTransactionAsync();
        await using (var locked = new NpgsqlCommand("select pg_advisory_xact_lock(5001)", holder, hold))
        {
            await locked.ExecuteNonQueryAsync();
        }

        var busy = await world.Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/en/approve", """{"version":1}""");
        foreach (var token in (string[])[$"{McqWorld.Reviewer}", "null"])
        {
            var reply = await world.Send(HttpMethod.Post, "/standard-mcqs/assign", $$"""{"language":"gu","ids":[{{id}}],"token":{{token}}}""");

            Assert.That((reply.Status, reply.Body), Is.EqualTo((HttpStatusCode.Conflict, busy.Body)));
        }

        Assert.That(await MembershipTestKit.CountAsync("assessment.mcq_assignments", "true"), Is.Zero);
    }

    // At most 5 seconds for the request to reach the held lock.
    private static async Task WaitForALockAsync()
    {
        for (var i = 0; i < 100; i++)
        {
            if (await TestDatabase.ScalarAsync<long>("select count(*) from pg_stat_activity where wait_event_type = 'Lock'", TestDatabase.OwnerConnection) > 0)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("No request waited for the lock");
    }
}
