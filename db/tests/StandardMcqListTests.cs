using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>What the class form needs from the list of standard MCQs (issue 513): the form's subject of each topic, and the book the class last added from.</summary>
public sealed class StandardMcqListTests
{
    private const int Teacher = 927101;
    private const string List = "/classes/9977/mcq/standard";

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.user_roles, platform.outbox, assessment.spot_quiz_responses, assessment.spot_quiz_submissions, assessment.spot_quiz_questions, assessment.spot_quizzes, "
            + "assessment.standard_mcq_questions, assessment.standard_mcqs, classes.class_students, classes.classes restart identity cascade");
        await MembershipTestKit.AddMemberAsync(Teacher, "Std Teacher", "1");
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"(9977, 'STD-1', 1, 'stdlnk1', 'Std One', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}), (9978, 'STD-2', 1, 'stdlnk2', 'Std Two', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}); "
            + "insert into assessment.standard_mcqs (id, code, language_id, level_id, topic, subject, lesson, name, sort_order) values "
            + "(998201, 'SL-1', 1, 3, 'Aqaed', 'Book one', 'L1', 'N1', 1), (998202, 'SL-2', 1, 3, 'Aqaed', 'Book two', 'L2', 'N2', 2), (998203, 'SL-3', 1, 3, 'Geography', 'Maps', 'L3', 'N3', 3); "
            + "insert into assessment.standard_mcq_questions (mcq_code, question, answer, option1) values ('SL-1', 'q', 'a', 'x'), ('SL-2', 'q', 'a', 'x'), ('SL-3', 'q', 'a', 'x')");
    }

    private async Task<JsonNode> ListAsync()
    {
        var reply = await kit.SendAsync(Teacher, HttpMethod.Get, List);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private static Task AddAsync(int id, int classId, string code, bool deactivated = false) =>
        TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (id, code, name, topic, class_id, mcq_code, deactivated_at, created_by) values "
            + $"({id}, 'STDQ{id}', 'Quiz', 'Topic', {classId}, '{code}', {(deactivated ? "now()" : "null")}, {Teacher})");

    [Test]
    public async Task TC_MCQFORM_R7_02_each_topic_names_its_subject_of_the_class_form()
    {
        var topics = (await ListAsync())["topics"]!.AsArray();

        Assert.That(topics.Select(t => ((string?)t!["topic"], (string?)t["formSubject"])), Is.EqualTo(((string?, string?)[])[("Aqaed", "aqaed"), ("Geography", null)]));
        Assert.That(topics[1]!.AsObject().ContainsKey("formSubject"), Is.True);
    }

    [Test]
    public async Task TC_MCQFORM_R8_01_the_last_book_is_that_of_the_class_s_newest_standard_MCQ_also_a_deactivated_one()
    {
        Assert.That((await ListAsync())["lastBook"], Is.Null);

        await AddAsync(998301, 9977, "SL-1");
        // Newer ones: of another class, and one that is not made from a standard MCQ.
        await AddAsync(998302, 9978, "SL-3");
        await TestDatabase.ExecuteAsync($"insert into assessment.spot_quizzes (id, code, name, topic, class_id, created_by) values (998303, 'STDQOWN', 'Own', 'Topic', 9977, {Teacher})");
        Assert.That((await ListAsync())["lastBook"]!.ToJsonString(), Is.EqualTo("""{"topic":"Aqaed","subject":"Book one"}"""));

        await AddAsync(998304, 9977, "SL-2", deactivated: true);
        Assert.That((string?)(await ListAsync())["lastBook"]!["subject"], Is.EqualTo("Book two"));
    }
}
