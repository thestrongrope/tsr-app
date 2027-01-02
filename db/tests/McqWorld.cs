using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>What the release 2 tests of the MCQ page share: an editor, two reviewers, a super admin, nobody, and the requests. Synthetic rows only.</summary>
internal sealed class McqWorld : IDisposable
{
    public const int Editor = 924001;
    public const int Nobody = 924002;
    public const int Reviewer = 924003;
    public const int Second = 924004;
    public const int SuperAdmin = 924005;

    public const string Question = """{"question":"Q1","answer":"A1","option1":"b","option2":null,"option3":null,"reason1":"why","reason2":null,"reason3":null}""";

    private readonly MembershipTestKit _kit = new();

    public static async Task<McqWorld> CreateAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.user_permissions, platform.outbox, platform.outbound_messages, notifications.user_notifications, notifications.notifications, "
            + "assessment.standard_mcq_questions, assessment.standard_mcqs, assessment.mcq_sets, assessment.mcq_texts, assessment.mcq_text_history, "
            + "assessment.mcq_assignments, assessment.mcq_terms, assessment.mcq_archive, assessment.spot_quiz_questions, assessment.spot_quizzes restart identity cascade");
        await MembershipTestKit.AddMemberAsync(Editor, "Page Editor", "1");
        await MembershipTestKit.AddMemberAsync(Nobody, "Page Nobody", "1");
        await MembershipTestKit.AddMemberAsync(Reviewer, "Page Reviewer", "1");
        await MembershipTestKit.AddMemberAsync(Second, "Second Reviewer", "2");
        var admin = await MembershipTestKit.AddMemberAsync(SuperAdmin, "Page Admin", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({admin}, 1)");
        await GrantAsync(Editor, "standard-mcqs:update:all");
        await GrantAsync(Reviewer, "standard-mcqs:review:all");
        await GrantAsync(Second, "standard-mcqs:review:all");
        return new McqWorld();
    }

    public void Dispose() => _kit.Dispose();

    public static Task GrantAsync(int token, string permission) => TestDatabase.ExecuteAsync(
        $"insert into access.user_permissions (user_id, permission) select id, '{permission}' from identity.users where token = {token}");

    public Task<MembershipTestKit.Reply> Send(HttpMethod method, string path, string? json = null, int caller = Editor) => _kit.SendAsync(caller, method, path, json);

    public Task<MembershipTestKit.Reply> SendUnsigned(HttpMethod method, string path) => _kit.SendUnsignedAsync(method, path);

    public static JsonNode Ok(MembershipTestKit.Reply reply)
    {
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return JsonNode.Parse(reply.Body)!;
    }

    public static void Refused(MembershipTestKit.Reply reply, HttpStatusCode status, string detail)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(JsonNode.Parse(reply.Body)!["detail"]!.GetValue<string>(), Is.EqualTo(detail));
    }

    public static string Text(int version, string name = "One", string questions = Question, string subject = "Book") =>
        $$"""{"version":{{version}},"topic":"Aqaed","subject":"{{subject}}","lesson":"1","name":"{{name}}","questions":[{{questions}}]}""";

    /// <summary>A new lesson of level Miqdad with its English text, a draft of version 1.</summary>
    public async Task<int> CreateAsync(string tail)
    {
        var reply = await Send(
            HttpMethod.Post, "/standard-mcqs/sets",
            $$"""{"code":"EN-{{tail}}","levels":[3],"topic":"Aqaed","subject":"Book","lesson":"1","name":"{{tail}}","questions":[{{Question}}]}""");
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        return JsonNode.Parse(reply.Body)!["id"]!.GetValue<int>();
    }

    public async Task ApproveAsync(int id, string language, int version) =>
        Ok(await Send(HttpMethod.Post, $"/standard-mcqs/sets/{id}/texts/{language}/approve", $$"""{"version":{{version}}}"""));

    public async Task TermAsync(string language, string kind, string english, string text) =>
        Ok(await Send(HttpMethod.Put, "/standard-mcqs/terms", $$"""{"language":"{{language}}","kind":"{{kind}}","english":"{{english}}","text":"{{text}}"}"""));
}
