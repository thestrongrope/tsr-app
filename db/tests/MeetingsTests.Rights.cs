using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Who may see and do what with a meeting (TEAM R27, R38, R54, R55).</summary>
public sealed partial class MeetingsTests
{
    private static (HttpMethod Method, string Path, string? Json)[] WriteRoutes(int id) =>
    [
        (HttpMethod.Patch, $"{Meetings}/{id}", """{"place":"x"}"""),
        (HttpMethod.Post, $"{Meetings}/{id}/cancel", """{"reason":"r"}"""),
        (HttpMethod.Post, $"{Meetings}/{id}/record", """{"marks":[]}"""),
        (HttpMethod.Post, $"{Meetings}/{id}/people", $$"""{"number":{{Stranger}}}"""),
        (HttpMethod.Delete, $"{Meetings}/{id}/people/{Coord}", null),
        (HttpMethod.Get, $"{Meetings}/{id}/person?number={Stranger}", null),
    ];

    [Test]
    public async Task TC_R27_01_a_member_a_stand_in_a_guest_and_HR_are_refused_and_nothing_is_written()
    {
        var id = await TeamMeetingAsync(Past);
        await OkAsync(Coord, HttpMethod.Post, $"{Meetings}/{id}/people", $$"""{"number":{{Guest}}}""");
        var before = await WrittenAsync();

        foreach (var (method, path, json) in WriteRoutes(id))
        {
            foreach (var caller in new[] { Member, StandIn, Guest })
            {
                Refused(await kit.SendAsync(caller, method, path, json), HttpStatusCode.Forbidden, NotTeamRunner);
            }

            // Super is HR with every right over teams, and no part in this meeting.
            foreach (var caller in new[] { Super, Stranger, Coord2 })
            {
                Refused(await kit.SendAsync(caller, method, path, json), HttpStatusCode.NotFound, NotFound);
            }

            Assert.That((await kit.SendUnsignedAsync(method, path, json)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}");
        }

        Refused(await ScheduleAsync(Member, TeamBody(Next)), HttpStatusCode.Forbidden, NotTeamRunner);
        Refused(await ScheduleAsync(Super, TeamBody(Next)), HttpStatusCode.NotFound, "Team not found");
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Post, Meetings, TeamBody(Next).ToJsonString())).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, $"{Meetings}/{id}")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, $"{Meetings}?from={Past}&to={Next}")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R38_01_only_present_people_and_those_invited_read_the_minutes()
    {
        var id = await GroupMeetingAsync(Past);
        var body = GroupBody(Next);
        body["led_by_number"] = Coord2;
        await ScheduledAsync(Lead, body);
        await RecordAsync(id, Lead, Marks((Guest, "present"), (Coord2, "present")), "Secret");
        await LeaveAsync(side, Coord2);
        await JoinAsync(side, Stranger, "coordinator");

        foreach (var caller in new[] { Lead, Coord, StandIn, Guest, Coord2, Stranger })
        {
            Assert.That((string)(await OpenAsync(id, caller))["minutes"]!, Is.EqualTo("Secret"), caller.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        foreach (var caller in new[] { Member, DataAdmin, Member2, Super })
        {
            Refused(await kit.SendAsync(caller, HttpMethod.Get, $"{Meetings}/{id}"), HttpStatusCode.NotFound, NotFound);
        }

        Refused(await kit.SendAsync(Lead, HttpMethod.Get, $"{Meetings}/999999"), HttpStatusCode.NotFound, NotFound);
    }

    [Test]
    public async Task TC_R38_02_no_member_number_leaves_but_to_those_who_may_record()
    {
        var body = TeamBody(Past);
        body["led_by_number"] = Coord;
        var id = await ScheduledAsync(Coord, body);

        foreach (var caller in new[] { Member, StandIn })
        {
            var reply = await OkAsync(caller, HttpMethod.Get, $"{Meetings}/{id}");
            Assert.That(reply.Body, Does.Not.Contain("9310"));
            Assert.That(reply.Json!["meeting"]!["led_by"]!.ToJsonString(), Is.EqualTo("\"Mt Coord\""));
        }

        var open = await OpenAsync(id, DataAdmin);
        Assert.That((int)open["led_by_number"]!, Is.EqualTo(Coord));
        Assert.That((int)Person(open, "Mt Member")["number"]!, Is.EqualTo(Member));
        Assert.That((bool)Person(open, "Mt Data")["you"]!, Is.True);
    }

    [Test]
    public async Task TC_R54_01_a_groups_meeting_is_scheduled_by_its_lead_and_recorded_by_the_one_named_to_lead_it()
    {
        Refused(await ScheduleAsync(Coord, GroupBody(Next)), HttpStatusCode.Forbidden, NotLead);
        Refused(await ScheduleAsync(Member, GroupBody(Next)), HttpStatusCode.NotFound, "Group not found");
        var body = GroupBody(Past);
        body["led_by_number"] = Coord2;
        var id = await ScheduledAsync(Lead, body);
        var other = await GroupMeetingAsync();

        Refused(await RecordAsync(id, Coord), HttpStatusCode.Forbidden, NotLeader);
        Refused(await ChangeAsync(id, Coord2, """{"place":"x"}"""), HttpStatusCode.Forbidden, NotLead);
        Refused(await InviteAsync(id, Guest, Coord2), HttpStatusCode.Forbidden, NotLead);
        Refused(await CancelAsync(other, Coord2), HttpStatusCode.Forbidden, NotLeader);
        var recorded = await RecordAsync(id, Coord2, Marks((Coord, "present")), "Done");

        Assert.That(recorded.Status, Is.EqualTo(HttpStatusCode.OK), recorded.Body);
        Assert.That((int)Person((await OpenAsync(id, Coord2)), "Mt Coord")["number"]!, Is.EqualTo(Coord));
        Assert.That((await OkAsync(Coord, HttpMethod.Get, $"{Meetings}/{id}")).Body, Does.Not.Contain("9310"));
    }

    [Test]
    public async Task TC_R54_02_who_is_named_to_lead_may_cancel_that_meeting_but_not_the_rest_of_the_repeat()
    {
        var body = GroupBody(Next);
        body["led_by_number"] = Coord2;
        body["repeat"] = new System.Text.Json.Nodes.JsonObject { ["every"] = "weekly", ["until"] = "2027-03-22" };
        var id = await ScheduledAsync(Lead, body);

        Refused(await CancelAsync(id, Coord2, scope: "following"), HttpStatusCode.Forbidden, NotLead);
        Assert.That((await CancelAsync(id, Coord2)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await CountAsync("access.meetings", "status = 'cancelled'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R55_01_a_group_with_no_lead_has_no_meeting()
    {
        await SetLeadAsync(null);
        var before = await WrittenAsync();

        Refused(await ScheduleAsync(Coord, GroupBody(Next)), HttpStatusCode.Conflict, NoLead);
        Refused(await ScheduleAsync(Stranger, GroupBody(Next)), HttpStatusCode.NotFound, "Group not found");
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }
}
