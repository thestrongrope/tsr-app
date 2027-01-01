using System.Globalization;
using System.Net;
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
