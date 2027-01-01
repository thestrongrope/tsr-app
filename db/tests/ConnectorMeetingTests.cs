using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The meetings report through a member's AI app, and setting how often a team or group should meet (issue 200, TEAM R83 and R84; the cases of the plan).
/// On the world of <see cref="ConnectorTests.TeamWorldAsync"/>; today is 16 December 2026.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string MeetingReport = "meeting_report";

    private static readonly string[] AllThree = ["Top", "Ladies", "Leads"];

    private static string[] Of(params string[] names) => names;

    private async Task<(int Team, int LadiesTeam, int Group)> MeetingWorldAsync()
    {
        await TeamWorldAsync();
        var team = await TeamAsync("Top");
        var ladies = await TeamAsync("Ladies", 2);
        await AddedAsync(team, Ann, "coordinator");
        await AddedAsync(team, Cal);
        var group = await GroupAsync("Leads", 1, team);
        await ScreenedAsync(HttpMethod.Patch, $"/admin/teams/{team}", """{"rhythm":"weekly"}""");

        var body = $$"""{"team_id":{{team}},"date":"2026-11-30","time":"11:00","timezone":"UTC","length_minutes":60,"place":"secret-place","link":"https://example.invalid/secret","agenda":"secret-agenda"}""";
        var scheduled = await kit.SendAsync(Ann, HttpMethod.Post, "/me/meetings", body);
        Assert.That(scheduled.Status, Is.EqualTo(HttpStatusCode.OK), scheduled.Body);
        var recorded = await kit.SendAsync(
            Ann, HttpMethod.Post, $"/me/meetings/{scheduled.Json!["meeting"]!["id"]}/record", $$"""{"marks":[{"number":{{Ann}},"mark":"present"}],"minutes":"secret-minutes"}""");
        Assert.That(recorded.Status, Is.EqualTo(HttpStatusCode.OK), recorded.Body);
        return (team, ladies, group);
    }

    private async Task<JsonNode> RouteAsync(int person, string path)
    {
        var reply = await kit.SendAsync(person, HttpMethod.Get, "/admin/meetings/report" + path);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private static List<string> EntryNames(JsonNode answer) => [.. answer["entries"]!.AsArray().Select(e => e!["name"]!.GetValue<string>())];

    [Test]
    public async Task TC_TEAM_R83_01_the_tools_answer_is_the_routes_for_the_same_person()
    {
        var (team, _, group) = await MeetingWorldAsync();

        var report = await AnswerAsync(Super, MeetingReport);
        var ofTeam = await AnswerAsync(Super, MeetingReport, $$"""{"team_id":{{team}}}""");
        var ofGroup = await AnswerAsync(Super, MeetingReport, $$"""{"group_id":{{group}}}""");

        Assert.That(report.ToJsonString(), Is.EqualTo((await RouteAsync(Super, string.Empty)).ToJsonString()));
        Assert.That(ofTeam.ToJsonString(), Is.EqualTo((await RouteAsync(Super, $"/teams/{team}")).ToJsonString()));
        Assert.That(ofGroup.ToJsonString(), Is.EqualTo((await RouteAsync(Super, $"/groups/{group}")).ToJsonString()));
        Assert.That(EntryNames(report), Is.EqualTo(AllThree));
        Assert.That(ofTeam["people"]!.AsArray(), Has.Count.EqualTo(2));
        Assert.That(
            ofTeam["meetings"]![0]!["people"]!.AsArray().Select(p => p!["mark"]?.ToString() ?? "not marked"), Is.EquivalentTo(Of("present", "not marked")), "TC-TEAM-R39-02");
        foreach (var answer in new[] { report, ofTeam, ofGroup })
        {
            Assert.That(answer.ToJsonString(), Does.Not.Contain("secret").And.Not.Contain("minutes").And.Not.Contain("agenda"), "TC-TEAM-R39-01");
        }
    }

    [Test]
    public async Task TC_TEAM_R83_01_it_narrows_by_state_and_gender_and_refuses_what_it_cannot_answer()
    {
        var (team, ladies, group) = await MeetingWorldAsync();

        Assert.That(EntryNames(await AnswerAsync(Super, MeetingReport, """{"state":"overdue"}""")), Is.EqualTo(Of("Top")));
        Assert.That(EntryNames(await AnswerAsync(Super, MeetingReport, """{"state":"not_set"}""")), Is.EqualTo(Of("Ladies", "Leads")));
        Assert.That(EntryNames(await AnswerAsync(Super, MeetingReport, """{"state":"on_time"}""")), Is.Empty);
        Assert.That(EntryNames(await AnswerAsync(Super, MeetingReport, """{"state":"waiting"}""")), Is.Empty);
        Assert.That(EntryNames(await AnswerAsync(Super, MeetingReport, """{"gender":2}""")), Is.EqualTo(Of("Ladies")));
        Assert.That(await RefusalAsync(Super, MeetingReport, """{"state":"late"}"""), Is.EqualTo("The argument state must be overdue, on_time, waiting or not_set"));
        Assert.That(await RefusalAsync(Super, MeetingReport, $$"""{"team_id":{{team}},"group_id":{{group}}}"""), Is.EqualTo("Give team_id or group_id, not both"));
        Assert.That(await RefusalAsync(Super, MeetingReport, $$"""{"team_id":{{ladies}},"state":"overdue"}"""), Is.EqualTo("state and gender narrow the whole report: leave them out for one team or group"));
        Assert.That(await RefusalAsync(Super, MeetingReport, """{"team_id":99999}"""), Is.EqualTo("Team not found"));
        Assert.That(await RefusalAsync(Super, MeetingReport, """{"group_id":99999}"""), Is.EqualTo("Group not found"));
    }

    [Test]
    public async Task TC_TEAM_R83_01_a_holder_for_ladies_sees_no_gents_and_without_the_right_there_is_no_tool()
    {
        var (team, _, _) = await MeetingWorldAsync();
        await GiveAsync(Narrow, "teams:manage:ladies");

        var report = await AnswerAsync(Narrow, MeetingReport);

        Assert.That(EntryNames(report), Is.EqualTo(Of("Ladies")));
        Assert.That(await RefusalAsync(Narrow, MeetingReport, $$"""{"team_id":{{team}}}"""), Is.EqualTo("Team not found"));
        Assert.That(await ToolNamesAsync(Narrow), Is.EquivalentTo((string[])[.. Tools, MeetingReport]), "listed without consent to changes, and no tool that changes");
        foreach (var person in new[] { Coordinator, GentsAdmin })
        {
            Assert.That(await ToolNamesAsync(person), Is.EquivalentTo(Tools));
            Assert.That(await RefusalAsync(person, MeetingReport), Is.EqualTo("Unknown tool: meeting_report"));
        }
    }

    [Test]
    public async Task TC_TEAM_R83_01_a_call_is_recorded_and_nothing_leaves_without_the_record()
    {
        await MeetingWorldAsync();

        await AnswerAsync(Super, MeetingReport);

        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs", "kind = 'teams' and rows = 3"), Is.EqualTo(1));
        await TestDatabase.ExecuteAsync("alter table platform.report_runs add constraint no_rows check (false) not valid");
        try
        {
            Assert.That(await RefusalAsync(Super, MeetingReport), Is.EqualTo("Something went wrong. Please try again."));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.report_runs drop constraint no_rows");
        }
    }

    [Test]
    public async Task TC_TEAM_R84_01_set_rhythm_for_three_teams_is_shown_with_old_and_new_and_made_only_after_the_yes()
    {
        var (team, ladies, group) = await MeetingWorldAsync();
        var before = await WrittenAsync();

        var proposal = await ProposedAsync(
            "set_rhythm",
            $$"""{"team_id":{{team}},"rhythm":"monthly"}""", $$"""{"team_id":{{ladies}},"rhythm":"when_needed"}""", $$"""{"group_id":{{group}},"rhythm":"does_not_meet"}""");

        Assert.That(Lines(proposal), Is.EqualTo(new[]
        {
            $"Set how often the team Top (gents, no. {team}) should meet to monthly (was weekly)",
            $"Set how often the team Ladies (ladies, no. {ladies}) should meet to when needed (was not set)",
            $"Set how often the group Leads (gents, no. {group}) should meet to does not meet (was not set)",
        }));
        Assert.That(await WrittenAsync(), Is.EqualTo(before));

        var made = await MadeAsync(proposal);

        Assert.That((bool)made["made"]!, Is.True);
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                "select concat_ws(',', (select string_agg(rhythm::text, ',' order by id) from access.teams), (select rhythm::text from access.team_groups))", TestDatabase.OwnerConnection),
            Is.EqualTo("monthly,when_needed,does_not_meet"));
    }

    [Test]
    public async Task TC_TEAM_R84_01_a_bad_set_rhythm_is_refused_in_the_screens_words_and_nothing_changes()
    {
        var (team, _, group) = await MeetingWorldAsync();
        var before = await WrittenAsync();

        foreach (var (change, detail) in new[]
        {
            ($$"""{"team_id":{{team}},"rhythm":"daily"}""", "Choose weekly, fortnightly, monthly, when needed or does not meet."),
            ($$"""{"team_id":{{team}}}""", "Choose weekly, fortnightly, monthly, when needed or does not meet."),
            ("""{"rhythm":"weekly"}""", "Give a team_id or a group_id."),
            ($$"""{"team_id":{{team}},"group_id":{{group}},"rhythm":"weekly"}""", "Give a team_id or a group_id."),
            ("""{"team_id":99999,"rhythm":"weekly"}""", "Team not found"),
            ("""{"group_id":99999,"rhythm":"weekly"}""", "Group not found"),
        })
        {
            Assert.That(await RefusalAsync(Super, "propose_team_changes", ChangesOf("set_rhythm", change)), Is.EqualTo(detail), change);
        }

        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        Assert.That((await ProposedAsync("set_rhythm", $$"""{"team_id":{{team}},"rhythm":"weekly"}"""))["proposal"], Is.Null, "the same again changes nothing");
    }
}
