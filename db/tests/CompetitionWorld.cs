using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// A quiz of our own with members who take it, through the API with a movable clock (capabilities/quiz-competition.md). Synthetic members only:
/// 923001 holds quiz:admin, 923002 quiz:admin and quiz:reset, 923004 holds nothing; the members of a test are added by number from 923010.
/// The quiz opens registration on 1 January 2027, runs on 2 January from 21:00 to 22:30 India time and leaves Home on 5 January.
/// </summary>
internal sealed class CompetitionWorld : IDisposable
{
    public const int Admin = 923001;
    public const int Resetter = 923002;
    public const int Member = 923004;
    public const string Admins = "/admin/competitions";
    public const string Registration = "2027-01-01T09:00:00+05:30";
    public const string Start = "2027-01-02T21:00:00+05:30";
    public const string End = "2027-01-02T22:30:00+05:30";
    public const string Leaves = "2027-01-05T00:00:00+05:30";

    private readonly MembershipTestKit kit;

    private CompetitionWorld(MembershipTestKit kit, ClaimKit.MovableClock clock) => (this.kit, Clock) = (kit, clock);

    public ClaimKit.MovableClock Clock { get; }

    public static async Task<CompetitionWorld> StartAsync()
    {
        await ClearAsync();
        var clock = new ClaimKit.MovableClock(At(Start).AddDays(-3));
        var kit = new MembershipTestKit(builder =>
        {
            builder.UseSetting("TSR_APP_WEB_BASE", "https://app.example.invalid");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock));
        });
        var world = new CompetitionWorld(kit, clock);
        await AddAsync(Admin);
        await AddAsync(Resetter);
        await AddAsync(Member);
        await TestDatabase.ExecuteAsync(
            "insert into access.user_permissions (user_id, permission) select id, 'quiz:admin:all' from identity.users where token in (923001, 923002)");
        await TestDatabase.ExecuteAsync(
            "insert into access.user_permissions (user_id, permission) select id, 'quiz:reset:all' from identity.users where token = 923002");
        return world;
    }

    /// <summary>Leaves no quiz behind: a live one would answer GET /quiz/info in another fixture.</summary>
    public static async Task ClearAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            """
            truncate access.user_permissions, platform.outbox, platform.outbound_messages, notifications.user_notifications, notifications.notifications,
              notifications.user_devices, assessment.quiz_state, assessment.competitions, platform.geo_countries restart identity cascade
            """);
    }

    public static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();

    public void To(string time) => Clock.Now = At(time);

    public static async Task AddAsync(int token, string country = "India", string city = "Mumbai")
    {
        await MembershipTestKit.AddMemberAsync(token, "quiz " + token, "1");
        await TestDatabase.ExecuteAsync(
            $"update membership.member_profiles p set city = '{city}', country = '{country}' from identity.users u where u.id = p.user_id and u.token = {token}");
    }

    public Task<MembershipTestKit.Reply> Send(HttpMethod method, string path, JsonNode? body = null, int? caller = Admin) =>
        caller is { } token ? kit.SendAsync(token, method, path, body?.ToJsonString()) : kit.SendUnsignedAsync(method, path, body?.ToJsonString());

    public async Task<JsonNode> Ok(HttpMethod method, string path, JsonNode? body = null, int? caller = Admin)
    {
        var reply = await Send(method, path, body, caller);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), $"{method} {path}: {reply.Body}");
        return reply.Json!;
    }

    public static JsonObject Question(string text, int correct, int options = 3, int? id = null)
    {
        var question = new JsonObject
        {
            ["text"] = text,
            ["options"] = new JsonArray([.. Enumerable.Range(1, options).Select(n => (JsonNode)JsonValue.Create($"{text} option {n}")!)]),
            ["correct_option"] = correct,
        };
        if (id is not null)
        {
            question["id"] = id;
        }

        return question;
    }

    public Task<JsonNode> Read(int id) => Ok(HttpMethod.Get, $"{Admins}/{id}");

    /// <summary>Saves the quiz as read, changed by <paramref name="change"/>.</summary>
    public async Task<MembershipTestKit.Reply> Put(int id, Action<JsonObject> change)
    {
        var body = (JsonObject)await Read(id);
        foreach (var field in new[] { "id", "kind", "state", "missing" })
        {
            body.Remove(field);
        }

        change(body);
        return await Send(HttpMethod.Put, $"{Admins}/{id}", body);
    }

    public async Task Save(int id, Action<JsonObject> change)
    {
        var reply = await Put(id, change);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    public async Task<MembershipTestKit.Reply> PutQuestions(int id, bool confirm, params JsonObject[] questions)
    {
        var version = (await Read(id))["version"]!.GetValue<int>();
        return await Send(HttpMethod.Put, $"{Admins}/{id}/episodes/1/questions", new JsonObject
        {
            ["version"] = version,
            ["confirm_entries"] = confirm,
            ["questions"] = new JsonArray([.. questions.Select(q => q.DeepClone())]),
        });
    }

    /// <summary>A complete Grand quiz in testing: three questions whose correct options are 1, 2 and 3, a passing score of 60, prizes of 1 and 2.</summary>
    public async Task<int> CreateAsync(Action<JsonObject>? change = null)
    {
        var id = (await Ok(HttpMethod.Post, Admins, new JsonObject { ["kind"] = "grand" }))["id"]!.GetValue<int>();
        await Save(id, body =>
        {
            body["title"] = "Synthetic Grand Quiz";
            body["series"] = "S1";
            body["registration_at"] = Registration;
            body["ends_at"] = End;
            body["leaves_home_at"] = Leaves;
            body["passing_percent"] = 60;
            body["prizes"] = JsonNode.Parse("""[{"label":"First","winners":1},{"label":"Second","winners":2}]""");
            body["episodes"]![0]!["starts_at"] = Start;
            change?.Invoke(body);
        });
        var saved = await PutQuestions(id, false, Question("One?", 1), Question("Two?", 2), Question("Three?", 3));
        Assert.That(saved.Status, Is.EqualTo(HttpStatusCode.OK), saved.Body);
        return id;
    }

    public async Task<MembershipTestKit.Reply> SetState(int id, string state)
    {
        var version = (await Read(id))["version"]!.GetValue<int>();
        return await Send(HttpMethod.Post, $"{Admins}/{id}/state", new JsonObject { ["state"] = state, ["version"] = version });
    }

    public async Task<int> CreateLiveAsync(Action<JsonObject>? change = null)
    {
        var id = await CreateAsync(change);
        var live = await SetState(id, "live");
        Assert.That(live.Status, Is.EqualTo(HttpStatusCode.OK), live.Body);
        return id;
    }

    /// <summary>The ids of the quiz's questions, in order.</summary>
    public async Task<int[]> QuestionIds(int id) =>
        [.. (await Ok(HttpMethod.Get, $"{Admins}/{id}/episodes/1/questions"))["questions"]!.AsArray().Select(q => q!["id"]!.GetValue<int>())];

    public static JsonObject Answers(IEnumerable<(int Question, int Option)> answers) =>
        new() { ["answers"] = new JsonArray([.. answers.Select(a => (JsonNode)new JsonObject { ["question_id"] = a.Question, ["option"] = a.Option })]) };

    public static string Episode(int id) => $"/competitions/{id}/episodes/1";

    public Task<MembershipTestKit.Reply> Enter(int id, int member, JsonObject answers) => Send(HttpMethod.Post, Episode(id) + "/entry", answers, member);

    /// <summary>An entry with the first <paramref name="correct"/> questions right and the rest wrong.</summary>
    public async Task<JsonNode> Score(int id, int member, int correct)
    {
        var ids = await QuestionIds(id);
        var reply = await Enter(id, member, Answers(ids.Select((q, i) => (q, i < correct ? i + 1 : ((i + 1) % 3) + 1))));
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    public Task<JsonNode> Look(int id, int member) => Ok(HttpMethod.Get, Episode(id), caller: member);

    public Task<JsonNode> Run(int id) => Ok(HttpMethod.Get, $"{Admins}/{id}/run");

    public async Task<JsonNode> Draw(int id, bool again = false) => await Ok(HttpMethod.Post, $"{Admins}/{id}/draw", new JsonObject { ["again"] = again });

    public Task<MembershipTestKit.Reply> LeaveOut(int id, int token, bool leftOut) =>
        Send(HttpMethod.Put, $"{Admins}/{id}/left-out/{token}", new JsonObject { ["left_out"] = leftOut });

    public static int[] Winners(JsonNode run) =>
        [.. run["prizes"]!.AsArray().SelectMany(p => p!["winners"]!.AsArray()).Select(w => w!["token"]!.GetValue<int>())];

    public static int[] Of(params int[] tokens) => tokens;

    public void Dispose() => kit.Dispose();
}
