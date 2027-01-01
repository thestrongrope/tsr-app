using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// How often a team or group should meet and the report of the overdue ones (issue 200, release 3 part B). Each test names its case of the plan's verification table (TC-...).
/// The world is that of <see cref="MeetingsTests"/>: two teams, one group, and now is Monday 1 March 2027, 12:00 UTC.
/// </summary>
public sealed partial class MeetingsTests
{
    private const string BadRhythm = "Choose weekly, fortnightly, monthly, when needed or does not meet.";

    private static readonly string[] Rhythms = ["weekly", "fortnightly", "monthly", "when_needed", "does_not_meet"];

    private Task<MembershipTestKit.Reply> RhythmAsync(string path, string rhythm, int caller = Super) =>
        kit.SendAsync(caller, HttpMethod.Patch, path, $$"""{"rhythm":"{{rhythm}}"}""");

    private Task<MembershipTestKit.Reply> TeamRhythmAsync(int of, string rhythm, int caller = Super) => RhythmAsync($"/admin/teams/{of}", rhythm, caller);

    private Task<MembershipTestKit.Reply> GroupRhythmAsync(string rhythm, int caller = Super) => RhythmAsync($"/admin/team-groups/{group}", rhythm, caller);

    private static async Task<string?> SetAtAsync(string table, int id) =>
        await TestDatabase.ScalarAsync<string>($"select to_char(rhythm_set_at at time zone 'utc', 'YYYY-MM-DD HH24:MI') from access.{table} where id = {id}", TestDatabase.OwnerConnection);

    [Test]
    public async Task TC_TEAM_R20_01_each_rhythm_of_a_team_and_a_group_is_kept_with_who_and_when()
    {
        var before = "not set";
        foreach (var rhythm in Rhythms)
        {
            var ofTeam = await TeamRhythmAsync(team, rhythm);
            var ofGroup = await GroupRhythmAsync(rhythm);

            Assert.That((string?)ofTeam.Json!["team"]!["rhythm"], Is.EqualTo(rhythm), ofTeam.Body);
            Assert.That((string?)ofGroup.Json!["group"]!["rhythm"], Is.EqualTo(rhythm), ofGroup.Body);
            foreach (var (table, column, id) in new[] { ("team_changes", "team_id", team), ("team_group_changes", "group_id", group) })
            {
                Assert.That(
                    await CountAsync($"access.{table}", $"{column} = {id} and change = 'rhythm_changed' and coalesce(old_value, 'not set') = '{before}' and new_value = '{rhythm}' and changed_by in (select id from identity.users where token = {Super})"),
                    Is.EqualTo(1), table + " " + rhythm);
            }

            before = rhythm;
        }

        var set = clock.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        Assert.That(await SetAtAsync("teams", team), Is.EqualTo(set));
        Assert.That(await SetAtAsync("team_groups", group), Is.EqualTo(set));
        Assert.That((await OkAsync(Super, HttpMethod.Get, "/admin/teams")).Json!["teams"]!.AsArray().Select(t => (string?)t!["rhythm"]), Is.EqualTo(new[] { "does_not_meet", null }));
    }

    [Test]
    public async Task TC_TEAM_R20_01_the_same_rhythm_again_changes_nothing_and_an_unknown_one_is_refused()
    {
        await TeamRhythmAsync(team, "weekly");
        await GroupRhythmAsync("monthly");
        var teamSet = await SetAtAsync("teams", team);
        var changes = (await CountAsync("access.team_changes"), await CountAsync("access.team_group_changes"), await CountAsync("platform.outbox"));
        clock.Now = clock.Now.AddDays(3);

        var again = (await TeamRhythmAsync(team, "weekly"), await GroupRhythmAsync("monthly"));

        Assert.That((again.Item1.Status, again.Item2.Status), Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.OK)));
        Assert.That(await SetAtAsync("teams", team), Is.EqualTo(teamSet));
        foreach (var body in new[] { """{"rhythm":"daily"}""", """{"rhythm":null}""", """{"rhythm":1}""" })
        {
            Refused(await kit.SendAsync(Super, HttpMethod.Patch, $"/admin/teams/{team}", body), HttpStatusCode.UnprocessableEntity, BadRhythm);
            Refused(await kit.SendAsync(Super, HttpMethod.Patch, $"/admin/team-groups/{group}", body), HttpStatusCode.UnprocessableEntity, BadRhythm);
        }

        Refused(await TeamRhythmAsync(team, "weekly", Coord), HttpStatusCode.Forbidden);
        Assert.That((await CountAsync("access.team_changes"), await CountAsync("access.team_group_changes"), await CountAsync("platform.outbox")), Is.EqualTo(changes));
    }
}

public sealed partial class MeetingsTests
{
    private const string Report = "/admin/meetings/report";
    private const int Hr = 931031;
    private const int HrLadies = 931032;

    private static async Task HrAsync()
    {
        var gents = await MembershipTestKit.AddMemberAsync(Hr, "Mt Hr", "1");
        var ladies = await MembershipTestKit.AddMemberAsync(HrLadies, "Mt Hrladies", "2");
        await TestDatabase.ExecuteAsync(
            "insert into access.user_permissions (user_id, permission, granted_by, reason) values "
            + $"({gents}, 'teams:manage:gents', {gents}, 't'), ({ladies}, 'teams:manage:ladies', {ladies}, 't')");
    }

    private async Task<List<JsonNode>> EntriesAsync(int caller = Super) =>
        [.. (await OkAsync(caller, HttpMethod.Get, Report)).Json!["entries"]!.AsArray().Select(e => e!)];

    private async Task<JsonNode> EntryAsync(string name, int caller = Super) => (await EntriesAsync(caller)).Single(e => (string)e["name"]! == name);

    private async Task<JsonNode> ReportOfAsync(string kind, int id, int caller = Super) => (await OkAsync(caller, HttpMethod.Get, $"{Report}/{kind}/{id}")).Json!;

    // A meeting on a past date, recorded with these marks.
    private async Task<int> HeldAsync(JsonObject body, int by, string marks = "[]", string? minutes = null)
    {
        var id = await ScheduledAsync(by, body);
        var reply = await RecordAsync(id, by, marks, minutes);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return id;
    }

    private static string Share(JsonNode report, string name) =>
        report["people"]!.AsArray().Where(p => (string)p!["name"]! == name)
            .Select(p => $"{p!["present"]}/{p["of"]} represented {p["represented"]} not marked {p["not_marked"]}").SingleOrDefault() ?? "none";

    [Test]
    public async Task TC_TEAM_R29_01_the_longest_overdue_comes_first_with_its_last_held_meeting()
    {
        await HrAsync();
        await TeamRhythmAsync(team, "weekly");
        await TeamRhythmAsync(side, "weekly");
        await HeldAsync(TeamBody("2027-02-08"), Coord);
        var other = Body("2027-02-15");
        other["team_id"] = side;
        await HeldAsync(other, Coord2);
        await TeamMeetingAsync("2027-03-22");

        var entries = await EntriesAsync();

        Assert.That(
            entries.Select(e => $"{e["kind"]} {e["name"]} {e["state"]} {e["overdue_days"]} {e["last_held"]} {e["next"]} {e["waiting"]}"),
            Is.EqualTo(Of("team Crew overdue 11 2027-02-08 2027-03-22 0", "team Side overdue 4 2027-02-15  0", "group Leads not_set    0")));
    }

    [Test]
    public async Task TC_TEAM_R30_01_when_needed_and_does_not_meet_are_apart_and_none_is_missing()
    {
        await TeamRhythmAsync(team, "when_needed");
        await TeamRhythmAsync(side, "does_not_meet");
        clock.Now = clock.Now.AddDays(100);

        var entries = await EntriesAsync();

        Assert.That(entries.Select(e => $"{e["name"]} {e["state"]} {e["overdue_days"]}"), Is.EqualTo(Of("Crew when_needed ", "Side does_not_meet ", "Leads not_set ")));
    }

    [Test]
    public async Task TC_TEAM_R68_01_what_has_no_rhythm_is_not_set_and_a_closed_team_is_gone()
    {
        await OkAsync(Super, HttpMethod.Post, $"/admin/teams/{side}/close", "{}");

        Assert.That((await EntriesAsync()).Select(e => $"{e["name"]} {e["state"]}"), Is.EqualTo(Of("Crew not_set", "Leads not_set")));
        Assert.That((await kit.SendAsync(Super, HttpMethod.Get, $"{Report}/teams/{side}")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task TC_TEAM_R67_01_the_reason_of_a_last_cancelled_meeting_stands_beside_overdue_and_one_waiting_is_counted()
    {
        await TeamRhythmAsync(team, "weekly");
        await HeldAsync(TeamBody("2027-02-08"), Coord);
        var missed = await ScheduledAsync(Coord, TeamBody("2027-02-15"));
        var called = await ScheduledAsync(Coord, TeamBody("2027-02-22"));
        await CancelAsync(called, Coord, "Holiday");

        var entry = await EntryAsync("Crew");
        var report = await ReportOfAsync("teams", team);

        Assert.That($"{entry["state"]} {entry["waiting"]} {entry["cancelled_reason"]}", Is.EqualTo("overdue 1 Holiday"));
        Assert.That(
            report["meetings"]!.AsArray().Select(m => $"{m!["date"]} {m["time"]} {m["timezone"]} {m["state"]} {m["reason"]}"),
            Is.EqualTo(Of("2027-02-22 11:00 UTC cancelled Holiday", "2027-02-15 11:00 UTC waiting ", "2027-02-08 11:00 UTC held ")));
        Assert.That(report["entry"]!.ToJsonString(), Is.EqualTo(entry.ToJsonString()));
        await RecordAsync(missed, Coord);
        Assert.That((string?)(await EntryAsync("Crew"))["state"], Is.EqualTo("overdue"), "15 February is more than 10 days ago");
    }

    [Test]
    public async Task TC_TEAM_R31_01_hr_the_coordinator_and_a_groups_lead_see_the_shares_and_nobody_else()
    {
        await HrAsync();
        await HeldAsync(TeamBody("2027-02-15"), Coord, Marks((Coord, "present"), (DataAdmin, "absent"), (Member, "excused"), (StandIn, "present")));
        await HeldAsync(TeamBody("2027-02-22"), Coord, Marks((Coord, "present"), (DataAdmin, "present")));
        await HeldAsync(GroupBody("2027-02-23"), Lead, Marks((Lead, "present"), (Coord2, "absent")));

        foreach (var caller in new[] { Super, Hr, Coord })
        {
            var report = await ReportOfAsync("teams", team, caller);
            Assert.That(Share(report, "Mt Data"), Is.EqualTo("1/2 represented 0 not marked 0"));
            Assert.That(Share(report, "Mt Member"), Is.EqualTo("0/0 represented 0 not marked 1"));
            Assert.That(report["people"]!.ToJsonString(), Does.Not.Contain("\"number\""));
        }

        foreach (var caller in new[] { Super, Hr, Lead })
        {
            var report = await ReportOfAsync("groups", group, caller);
            Assert.That(Share(report, "Mt Second"), Is.EqualTo("0/1 represented 0 not marked 0"));
        }

        foreach (var (caller, path) in new[]
        {
            (Member, $"teams/{team}"), (DataAdmin, $"teams/{team}"), (StandIn, $"teams/{team}"), (Coord, $"teams/{side}"), (Coord, $"groups/{group}"), (Lead, $"teams/{team}"),
            (HrLadies, $"teams/{team}"), (HrLadies, $"groups/{group}"), (Super, "teams/999999"), (Super, "groups/999999"),
        })
        {
            var reply = await kit.SendAsync(caller, HttpMethod.Get, $"{Report}/{path}");
            Refused(reply, HttpStatusCode.NotFound, path.StartsWith("teams", StringComparison.Ordinal) ? "Team not found" : "Group not found");
        }

        foreach (var caller in new[] { Member, Coord, Lead })
        {
            Refused(await kit.SendAsync(caller, HttpMethod.Get, Report), HttpStatusCode.Forbidden, "You cannot manage teams");
        }

        Assert.That(await EntriesAsync(HrLadies), Is.Empty);
        Assert.That((await EntriesAsync(Hr)).Count, Is.EqualTo(3));
        Assert.That((await kit.SendAsync(0, HttpMethod.Get, Report)).Status, Is.EqualTo(HttpStatusCode.Forbidden), "a guest");
    }

    [Test]
    public async Task TC_TEAM_R39_01_no_answer_of_the_report_holds_minutes_agenda_place_or_link()
    {
        var body = TeamBody("2027-02-22");
        body["place"] = "secret-place";
        body["link"] = "https://example.invalid/secret-link";
        body["agenda"] = "secret-agenda";
        await HeldAsync(body, Coord, minutes: "secret-minutes");
        var next = TeamBody("2027-03-15");
        next["place"] = "secret-place";
        await ScheduledAsync(Coord, next);

        foreach (var path in new[] { Report, $"{Report}/teams/{team}", $"{Report}/groups/{group}" })
        {
            var answer = (await OkAsync(Super, HttpMethod.Get, path)).Body;
            foreach (var word in new[] { "secret", "agenda", "minutes", "place", "link" })
            {
                Assert.That(answer, Does.Not.Contain(word), path);
            }
        }
    }

    // Each meeting's people as "name mark [represented] [uninvited]", or "no list".
    private static IEnumerable<string> WhoCame(JsonNode report) =>
        report["meetings"]!.AsArray().Select(m => $"{m!["date"]} " + (m["people"] is JsonArray people
            ? string.Join(", ", people.Select(p => $"{p!["name"]} {p["mark"]?.ToString() ?? "not marked"}{((bool)p["represented"]! ? " represented" : string.Empty)}{((bool)p["uninvited"]! ? " uninvited" : string.Empty)}"))
            : "no list"));

    [Test]
    public async Task TC_TEAM_R39_02_each_held_meeting_says_who_came_and_no_other_meeting_does()
    {
        await HrAsync();
        await JoinAsync(team, Guest);
        var body = TeamBody("2027-02-08");
        body["place"] = "secret-place";
        body["agenda"] = "secret-agenda";
        await HeldAsync(body, Coord, Marks((Coord, "absent"), (StandIn, "present"), (DataAdmin, "absent"), (Member, "excused"), (Stranger, "present")), "secret-minutes");
        await ScheduledAsync(Coord, TeamBody("2027-02-15"));
        await CancelAsync(await ScheduledAsync(Coord, TeamBody("2027-02-22")), Coord, "Holiday");

        foreach (var caller in new[] { Super, Hr, Coord })
        {
            var report = await ReportOfAsync("teams", team, caller);

            Assert.That(
                WhoCame(report),
                Is.EqualTo(Of(
                    "2027-02-22 no list",
                    "2027-02-15 no list",
                    "2027-02-08 Mt Coord absent represented, Mt Data absent, Mt Guest not marked, Mt Member excused, Mt Standin present, Mt Stranger present uninvited")));
            var text = report.ToJsonString();
            foreach (var word in new[] { "\"number\"", "token", "secret", "agenda", "minutes", "place", "link" })
            {
                Assert.That(text, Does.Not.Contain(word));
            }
        }

        Refused(await kit.SendAsync(Member, HttpMethod.Get, $"{Report}/teams/{team}"), HttpStatusCode.NotFound, "Team not found");
    }

    [Test]
    public async Task TC_TEAM_R63_01_the_coordinator_whose_stand_in_came_is_represented()
    {
        await HeldAsync(TeamBody("2027-02-22"), Coord, Marks((Coord, "absent"), (StandIn, "present")));

        Assert.That(Share(await ReportOfAsync("teams", team), "Mt Coord"), Is.EqualTo("1/1 represented 1 not marked 0"));
    }

    [Test]
    public async Task TC_TEAM_R64_01_one_who_joined_halfway_is_counted_only_in_what_they_were_invited_to()
    {
        await HeldAsync(TeamBody("2027-02-15"), Coord, Marks((Coord, "present")));
        await JoinAsync(team, Guest);
        await HeldAsync(TeamBody("2027-02-22"), Coord, Marks((Guest, "present")));

        var report = await ReportOfAsync("teams", team);

        Assert.That(Share(report, "Mt Guest"), Is.EqualTo("1/1 represented 0 not marked 0"));
        Assert.That(Share(report, "Mt Data"), Is.EqualTo("0/0 represented 0 not marked 2"));
    }

    [Test]
    public async Task TC_TEAM_R65_01_an_invited_person_without_a_mark_is_not_marked_and_not_absent()
    {
        await HeldAsync(TeamBody("2027-02-22"), Coord, Marks((Coord, "present")));

        Assert.That(Share(await ReportOfAsync("teams", team), "Mt Member"), Is.EqualTo("0/0 represented 0 not marked 1"));
    }

    [Test]
    public async Task TC_TEAM_R31_01_only_the_meetings_of_the_last_12_months_are_counted()
    {
        await HeldAsync(TeamBody("2027-02-22"), Coord, Marks((Coord, "present")));
        clock.Now = clock.Now.AddMonths(13);

        var report = await ReportOfAsync("teams", team);

        Assert.That(report["meetings"]!.AsArray(), Is.Empty);
        Assert.That(report["people"]!.AsArray(), Is.Empty);
        Assert.That((string?)report["entry"]!["last_held"], Is.EqualTo("2027-02-22"));
    }
}
