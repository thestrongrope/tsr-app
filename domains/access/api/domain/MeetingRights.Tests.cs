using NUnit.Framework;

namespace Tsr.Access.Api.Domain;

public sealed class MeetingRightsTests
{
    // position | in group | leads group | leads meeting | row | status  =>  sees, invited, changes, records
    private static string Team(string? position, string? row = null, string status = "planned", bool leadsMeeting = false) =>
        Say(MeetingRights.Of(new MeetingFacts(status, true, position, false, false, false, leadsMeeting, row)));

    private static string Group(bool inGroup, bool lead = false, bool leadsMeeting = false, string? row = null, string status = "planned", bool open = true) =>
        Say(MeetingRights.Of(new MeetingFacts(status, false, null, open, inGroup, lead, leadsMeeting, row)));

    private static string Say(MeetingRight r) => $"{(r.Sees ? "sees" : "-")} {(r.Invited ? "invited" : "-")} {(r.Changes ? "changes" : "-")} {(r.Records ? "records" : "-")}";

    [TestCase("coordinator", "sees invited changes records")]
    [TestCase("data_administrator", "sees invited changes records")]
    [TestCase("member", "sees invited - -")]
    [TestCase(null, "- - - -")]
    public void TC_R27_01_a_teams_meeting_is_changed_and_recorded_by_its_coordinators_and_data_administrators(string? position, string expected) =>
        Assert.That(Team(position), Is.EqualTo(expected));

    [Test]
    public void TC_R38_01_a_planned_meeting_follows_the_team_and_the_hand_changes()
    {
        Assert.That(Team(null, "by_hand"), Is.EqualTo("sees invited - -"), "a guest");
        Assert.That(Team("member", "taken_off"), Is.EqualTo("sees - - -"), "a member taken off still reads it");
        Assert.That(Team(null, "taken_off"), Is.EqualTo("- - - -"));
        Assert.That(Team("coordinator", "taken_off"), Is.EqualTo("sees - changes records"));
        Assert.That(Team(null, "by_team"), Is.EqualTo("- - - -"), "a former member of a meeting not yet written down");
    }

    [TestCase("held")]
    [TestCase("cancelled")]
    public void TC_R38_01_a_meeting_no_longer_planned_is_invited_by_what_was_written_down(string status)
    {
        Assert.That(Team(null, "by_team", status), Is.EqualTo("sees invited - -"), "a former member who was invited");
        Assert.That(Team(null, "uninvited", status), Is.EqualTo("sees invited - -"));
        Assert.That(Team("member", null, status), Is.EqualTo("sees - - -"), "somebody who joined later");
        Assert.That(Team(null, "taken_off", status), Is.EqualTo("- - - -"));
    }

    [Test]
    public void TC_R54_01_a_groups_meeting_is_changed_by_its_lead_and_recorded_by_the_lead_and_who_leads_it()
    {
        Assert.That(Group(true, lead: true), Is.EqualTo("sees invited changes records"));
        Assert.That(Group(true), Is.EqualTo("sees invited - -"), "a coordinator or a stand-in");
        Assert.That(Group(true, leadsMeeting: true), Is.EqualTo("sees invited - records"));
        Assert.That(Group(false, leadsMeeting: true, row: "by_hand"), Is.EqualTo("sees invited - records"));
        Assert.That(Group(false, leadsMeeting: true), Is.EqualTo("- - - -"), "named to lead and no longer invited");
        Assert.That(Group(false), Is.EqualTo("- - - -"));
    }

    [Test]
    public void TC_R54_01_who_led_a_groups_meeting_corrects_it_only_while_still_of_the_open_group()
    {
        Assert.That(Group(true, leadsMeeting: true, row: "by_team", status: "held"), Is.EqualTo("sees invited - records"));
        Assert.That(Group(false, leadsMeeting: true, row: "by_team", status: "held"), Is.EqualTo("sees invited - -"), "left the group since");
        Assert.That(Group(false, leadsMeeting: true, row: "by_hand", open: false), Is.EqualTo("sees invited - -"), "a guest, and the group is closed");
    }

    [Test]
    public void TC_R54_01_who_leads_a_teams_meeting_gains_no_right_over_it() =>
        Assert.That(Team("member", leadsMeeting: true), Is.EqualTo("sees invited - -"));
}
