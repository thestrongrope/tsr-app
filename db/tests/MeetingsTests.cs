using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Identity.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Team meetings, release 3 part A (issue 200): scheduling, recording, who sees what. Each test names its case of the plan's verification table (TC-...).
/// Synthetic people 931001 and up, emails on .invalid. Now is Monday 1 March 2027, 12:00 UTC (a clock the tests own). Files: this one (the world, scheduling), .Running, .Rights and .Records.
/// </summary>
public sealed partial class MeetingsTests
{
    private const string Meetings = "/me/meetings";
    private const string NotFound = "Meeting not found";
    private const string NotTeamRunner = "Only a coordinator or data administrator of the team can do that.";
    private const string NotLead = "Only the group's lead can do that.";
    private const string NotLeader = "Only the group's lead or the person leading this meeting can do that.";
    private const string NoLead = "HR must name a lead for this group before it can meet.";
    private const string Taken = "There is already a meeting at that time.";
    private const string Recorded = "This meeting has been recorded.";
    private const string Cancelled = "This meeting is cancelled.";
    private const string NotStarted = "This meeting has not started yet.";

    private const int Super = 931001;
    private const int Lead = 931002;
    private const int Coord = 931011;
    private const int DataAdmin = 931012;
    private const int Member = 931013;
    private const int StandIn = 931014;
    private const int Coord2 = 931015;
    private const int Member2 = 931016;
    private const int Guest = 931021;
    private const int Stranger = 931022;

    private const string Past = "2027-03-01";
    private const string Next = "2027-03-08";

    private static readonly DateTimeOffset Start = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ClaimKit.MovableClock clock = new(Start);
    private MembershipTestKit kit = null!;
    private int minutesOn;
    private int team;
    private int side;
    private int group;

    [OneTimeSetUp]
    public void StartKit() => kit = new MembershipTestKit(services =>
    {
        services.AddSingleton<IFirebaseAccounts>(new FakeFirebase());
        services.AddSingleton<TimeProvider>(clock);
    });

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        // The rate limit lives as long as the API: each test starts two minutes later on the same day.
        clock.Now = Start.AddMinutes(2 * ++minutesOn);
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.teams, access.team_members, access.team_changes, access.team_groups, access.team_group_teams, access.team_group_changes, access.team_stand_ins, "
            + "access.meetings, access.meeting_people, access.meeting_changes, access.user_permissions, platform.outbox restart identity cascade");
        var super = await MembershipTestKit.AddMemberAsync(Super, "Mt Super", "1");
        foreach (var (token, name, gender) in People)
        {
            await MembershipTestKit.AddMemberAsync(token, name, gender);
        }

        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({super}, 1)");
        team = await NewTeamAsync("Crew", (Coord, "coordinator"), (DataAdmin, "data_administrator"), (Member, "member"), (StandIn, "member"));
        side = await NewTeamAsync("Side", (Coord2, "coordinator"), (Member2, "member"));
        await OkAsync(Super, HttpMethod.Post, $"/admin/teams/{team}/members/{Coord}/stand-in", $$"""{"token":{{StandIn}}}""");
        group = (int)(await OkAsync(Super, HttpMethod.Post, "/admin/team-groups", $$"""{"name":"Leads","gender":1,"team_ids":[{{team}},{{side}}]}""")).Json!["group"]!["id"]!;
        await SetLeadAsync(Lead);
    }

    private static readonly (int Token, string Name, string Gender)[] People =
    [
        (Lead, "Mt Lead", "1"), (Coord, "Mt Coord", "1"), (DataAdmin, "Mt Data", "1"), (Member, "Mt Member", "1"), (StandIn, "Mt Standin", "1"),
        (Coord2, "Mt Second", "1"), (Member2, "Mt Other", "1"), (Guest, "Mt Guest", "2"), (Stranger, "Mt Stranger", "1"),
    ];

    private async Task<int> NewTeamAsync(string name, params (int Token, string Position)[] members)
    {
        var id = (int)(await OkAsync(Super, HttpMethod.Post, "/admin/teams", $$"""{"name":"{{name}}","gender":1}""")).Json!["team"]!["id"]!;
        foreach (var (token, position) in members)
        {
            await JoinAsync(id, token, position);
        }

        return id;
    }

    private Task<MembershipTestKit.Reply> JoinAsync(int to, int token, string position = "member") =>
        OkAsync(Super, HttpMethod.Post, $"/admin/teams/{to}/members", $$"""{"token":{{token}},"position":"{{position}}"}""");

    private Task<MembershipTestKit.Reply> LeaveAsync(int from, int token) => OkAsync(Super, HttpMethod.Post, $"/admin/teams/{from}/members/{token}/remove", "{}");

    private Task<MembershipTestKit.Reply> SetLeadAsync(int? token) => OkAsync(Super, HttpMethod.Patch, $"/admin/team-groups/{group}", $$"""{"lead_token":{{token?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}}}""");

    private async Task<MembershipTestKit.Reply> OkAsync(int caller, HttpMethod method, string path, string? json = null)
    {
        var reply = await kit.SendAsync(caller, method, path, json);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), method + " " + path + " " + reply.Body);
        return reply;
    }

    private static JsonObject Body(string date, string time = "11:00", string zone = "UTC") =>
        new() { ["date"] = date, ["time"] = time, ["timezone"] = zone, ["length_minutes"] = 60 };

    private JsonObject TeamBody(string date, string time = "11:00", string zone = "UTC")
    {
        var body = Body(date, time, zone);
        body["team_id"] = team;
        return body;
    }

    private JsonObject GroupBody(string date, string time = "11:00")
    {
        var body = Body(date, time);
        body["group_id"] = group;
        return body;
    }

    private Task<MembershipTestKit.Reply> ScheduleAsync(int caller, JsonObject body) => kit.SendAsync(caller, HttpMethod.Post, Meetings, body.ToJsonString());

    private async Task<int> ScheduledAsync(int caller, JsonObject body)
    {
        var reply = await ScheduleAsync(caller, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return (int)reply.Json!["meeting"]!["id"]!;
    }

    private Task<int> TeamMeetingAsync(string date = Next) => ScheduledAsync(Coord, TeamBody(date));

    private Task<int> GroupMeetingAsync(string date = Next) => ScheduledAsync(Lead, GroupBody(date));

    private async Task<JsonNode> OpenAsync(int id, int caller) => (await OkAsync(caller, HttpMethod.Get, $"{Meetings}/{id}")).Json!["meeting"]!;

    private async Task<List<JsonNode>> MineAsync(int caller, string from = "2027-02-20", string to = "2027-05-01") =>
        [.. (await OkAsync(caller, HttpMethod.Get, $"{Meetings}?from={from}&to={to}")).Json!["meetings"]!.AsArray().Select(m => m!)];

    private async Task<List<int>> IdsAsync(int caller) => [.. (await MineAsync(caller)).Select(m => (int)m["id"]!)];

    // The names of those invited, in the order shown.
    private static List<string> Names(JsonNode meeting) => [.. meeting["people"]!.AsArray().Select(p => (string)p!["name"]!)];

    private static JsonNode Person(JsonNode meeting, string name) => meeting["people"]!.AsArray().Single(p => (string)p!["name"]! == name)!;

    private static async Task<(long Meetings, long People, long Changes)> WrittenAsync() =>
        (await CountAsync("access.meetings"), await CountAsync("access.meeting_people"), await CountAsync("access.meeting_changes"));

    private static Task<long> CountAsync(string table, string where = "true") => MembershipTestKit.CountAsync(table, where);

    private static void Refused(MembershipTestKit.Reply reply, HttpStatusCode status, string? detail = null)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(reply.Detail, detail is null ? Is.Not.Empty : Is.EqualTo(detail), reply.Body);
    }

    private static List<string> Of(params string[] values) => [.. values];

    [Test]
    public async Task TC_R21_01_every_present_member_sees_a_scheduled_meeting_with_all_it_says()
    {
        var body = TeamBody(Next, "22:00", "Asia/Kolkata");
        body["place"] = "  Room one ";
        body["link"] = "https://example.invalid/call";
        body["agenda"] = "One\nTwo";
        body["led_by_number"] = DataAdmin;

        var id = await ScheduledAsync(DataAdmin, body);

        foreach (var member in new[] { Coord, DataAdmin, Member, StandIn })
        {
            var meeting = await OpenAsync(id, member);
            Assert.That(
                $"{meeting["team"]!["name"]}|{meeting["group"]}|{meeting["starts_at"]}|{meeting["date"]}|{meeting["time"]}|{meeting["timezone"]}|{meeting["length_minutes"]}|{meeting["place"]}|{meeting["link"]}|{meeting["agenda"]}|{meeting["led_by"]}|{meeting["status"]}",
                Is.EqualTo("Crew||2027-03-08T16:30:00Z|2027-03-08|22:00|Asia/Kolkata|60|Room one|https://example.invalid/call|One\nTwo|Mt Data|planned"));
            Assert.That(Names(meeting), Is.EqualTo(Of("Mt Coord", "Mt Data", "Mt Member", "Mt Standin")));
            Assert.That(await IdsAsync(member), Is.EqualTo(new[] { id }));
        }

        Assert.That(await IdsAsync(Coord2), Is.Empty);
    }

    [Test]
    public async Task TC_R21_01_a_team_and_a_group_say_who_may_schedule_their_meetings()
    {
        foreach (var (caller, expected) in new[] { (Coord, "true"), (DataAdmin, "true"), (Member, "false"), (StandIn, "false") })
        {
            var mine = (await OkAsync(caller, HttpMethod.Get, "/me/teams")).Json!;
            Assert.That(mine["teams"]![0]!["can_schedule"]!.ToJsonString(), Is.EqualTo(expected), caller.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.That((await OkAsync(Lead, HttpMethod.Get, "/me/teams")).Json!["groups"]![0]!["can_schedule"]!.ToJsonString(), Is.EqualTo("true"));
        Assert.That((await OkAsync(Coord, HttpMethod.Get, "/me/teams")).Json!["groups"]![0]!["can_schedule"]!.ToJsonString(), Is.EqualTo("false"));
    }

    [Test]
    public async Task TC_R21_02_a_groups_meeting_invites_its_lead_the_coordinators_and_their_stand_ins()
    {
        var id = await GroupMeetingAsync();

        var meeting = await OpenAsync(id, Lead);

        Assert.That(Names(meeting), Is.EqualTo(Of("Mt Coord", "Mt Lead", "Mt Second", "Mt Standin")));
        Assert.That(Person(meeting, "Mt Standin")["stands_in_for"]!.ToJsonString(), Is.EqualTo("""["Mt Coord"]"""));
        Assert.That((await kit.SendAsync(Member, HttpMethod.Get, $"{Meetings}/{id}")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await IdsAsync(StandIn), Is.EqualTo(new[] { id }));
    }

    [Test]
    public async Task TC_R22_01_a_repeat_writes_each_date_at_the_same_local_time_across_a_change_of_the_clocks()
    {
        var body = TeamBody("2027-03-21", "22:00", "Europe/London");
        body["repeat"] = new JsonObject { ["every"] = "weekly", ["until"] = "2027-04-05" };

        var first = await OpenAsync(await ScheduledAsync(Coord, body), Coord);

        var all = await MineAsync(Coord);
        Assert.That(all.Select(m => $"{m["date"]} {m["time"]} {m["starts_at"]}"), Is.EqualTo(Of(
            "2027-03-21 22:00 2027-03-21T22:00:00Z", "2027-03-28 22:00 2027-03-28T21:00:00Z", "2027-04-04 22:00 2027-04-04T21:00:00Z")));
        Assert.That(all.Select(m => (bool)m["repeats"]!), Is.All.True);
        Assert.That((string)first["repeat_until"]!, Is.EqualTo("2027-04-04"));
    }

    [TestCase("fortnightly", "2027-04-09", "2027-03-09 2027-03-23 2027-04-06")]
    [TestCase("monthly", "2027-05-11", "2027-03-09 2027-04-13 2027-05-11")]
    public async Task TC_R22_01_fortnightly_and_monthly_repeats(string every, string until, string dates)
    {
        var body = TeamBody("2027-03-09");
        body["repeat"] = new JsonObject { ["every"] = every, ["until"] = until };

        await ScheduledAsync(Coord, body);

        Assert.That(string.Join(' ', (await MineAsync(Coord, to: "2027-05-20")).Select(m => (string)m["date"]!)), Is.EqualTo(dates));
    }

    [TestCase("daily", "2027-04-01")]
    [TestCase("weekly", "2027-03-07")]
    [TestCase("weekly", "2028-03-02")]
    [TestCase("weekly", "soon")]
    public async Task TC_R22_01_a_repeat_outside_its_limits_writes_nothing(string every, string until)
    {
        var body = TeamBody(Next);
        body["repeat"] = new JsonObject { ["every"] = every, ["until"] = until };
        var before = await WrittenAsync();

        Refused(await ScheduleAsync(Coord, body), HttpStatusCode.UnprocessableEntity);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [TestCase("date", "\"2028-03-02\"")]
    [TestCase("date", "\"1999-12-31\"")]
    [TestCase("date", "\"8 March\"")]
    [TestCase("time", "\"25:00\"")]
    [TestCase("timezone", "\"Mars/Base\"")]
    [TestCase("length_minutes", "4")]
    [TestCase("length_minutes", "721")]
    [TestCase("length_minutes", "\"60\"")]
    [TestCase("place", "5")]
    [TestCase("link", "\"ftp://example.invalid\"")]
    [TestCase("link", "\"javascript:alert(1)\"")]
    [TestCase("agenda", "\"a\\u0000b\"")]
    [TestCase("led_by_number", "931022")]
    [TestCase("group_id", "1")]
    public async Task TC_R21_01_a_bad_field_is_422_and_nothing_is_written(string field, string json)
    {
        var body = TeamBody(Next);
        body[field] = JsonNode.Parse(json);
        var before = await WrittenAsync();

        Refused(await ScheduleAsync(Coord, body), HttpStatusCode.UnprocessableEntity);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R21_01_the_same_time_twice_is_409_and_a_cancelled_one_frees_it()
    {
        var id = await TeamMeetingAsync();
        var weekly = TeamBody(Past);
        weekly["repeat"] = new JsonObject { ["every"] = "weekly", ["until"] = "2027-03-22" };
        var before = await WrittenAsync();

        Refused(await ScheduleAsync(Coord, TeamBody(Next)), HttpStatusCode.Conflict, Taken);
        Refused(await ScheduleAsync(Coord, weekly), HttpStatusCode.Conflict, Taken);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        await OkAsync(Coord, HttpMethod.Post, $"{Meetings}/{id}/cancel", """{"reason":"Moved"}""");
        await TeamMeetingAsync();
    }

    [Test]
    public async Task TC_R28_01_the_list_takes_at_most_100_days()
    {
        await OkAsync(Coord, HttpMethod.Get, $"{Meetings}?from=2027-01-01&to=2027-04-10");
        foreach (var query in Of("from=2027-01-01&to=2027-04-11", "from=2027-03-02&to=2027-03-01", "from=2027-03-01", "from=x&to=2027-03-01"))
        {
            Refused(await kit.SendAsync(Coord, HttpMethod.Get, $"{Meetings}?{query}"), HttpStatusCode.UnprocessableEntity, "Choose from and to dates at most 100 days apart.");
        }
    }
}
