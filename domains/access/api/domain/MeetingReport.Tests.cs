using System.Globalization;
using NUnit.Framework;

namespace Tsr.Access.Api.Domain;

public sealed class MeetingReportTests
{
    private static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static string Say(RhythmState s) => s.Days is int days ? $"{s.State} {days}" : s.State;

    [TestCase("weekly", 10)]
    [TestCase("fortnightly", 17)]
    [TestCase("monthly", 35)]
    public void TC_TEAM_R66_01_the_last_day_on_time_and_the_first_overdue_counted_from_the_last_held_meeting(string rhythm, int days)
    {
        var held = new HeldMeeting(At("2027-03-01T11:00:00Z"), "UTC");
        var day = At("2027-03-01T12:00:00Z").AddDays(days);

        Assert.That(Say(MeetingReport.StateOf(rhythm, At("2026-01-01T00:00:00Z"), held, day)), Is.EqualTo("on_time"));
        Assert.That(Say(MeetingReport.StateOf(rhythm, At("2026-01-01T00:00:00Z"), held, day.AddDays(1))), Is.EqualTo("overdue 1"));
        Assert.That(Say(MeetingReport.StateOf(rhythm, At("2026-01-01T00:00:00Z"), held, day.AddDays(8))), Is.EqualTo("overdue 8"));
    }

    [TestCase("weekly", 10)]
    [TestCase("fortnightly", 17)]
    [TestCase("monthly", 35)]
    public void TC_TEAM_R66_01_before_the_first_meeting_it_counts_from_the_day_the_rhythm_was_set(string rhythm, int days)
    {
        var set = At("2027-03-01T23:30:00Z");

        Assert.That(Say(MeetingReport.StateOf(rhythm, set, null, At("2027-03-01T00:10:00Z").AddDays(days))), Is.EqualTo("on_time"));
        Assert.That(Say(MeetingReport.StateOf(rhythm, set, null, At("2027-03-02T00:00:00Z").AddDays(days))), Is.EqualTo("overdue 1"));
    }

    // London's clocks go forward on 28 March 2027: the days are those of the meeting's own zone, whatever their length.
    [Test]
    public void TC_TEAM_R66_01_days_are_those_of_the_meetings_zone_across_a_change_of_the_clocks()
    {
        var held = new HeldMeeting(At("2027-03-21T22:00:00Z"), "Europe/London");

        Assert.That(Say(MeetingReport.StateOf("weekly", null, held, At("2027-03-31T22:59:00Z"))), Is.EqualTo("on_time"));
        Assert.That(Say(MeetingReport.StateOf("weekly", null, held, At("2027-03-31T23:00:00Z"))), Is.EqualTo("overdue 1"));
    }

    [TestCase("when_needed", "when_needed")]
    [TestCase("does_not_meet", "does_not_meet")]
    [TestCase(null, "not_set")]
    public void TC_TEAM_R30_01_what_has_no_period_is_never_overdue(string? rhythm, string state) =>
        Assert.That(
            Say(MeetingReport.StateOf(rhythm, rhythm is null ? null : At("2020-01-01T00:00:00Z"), null, At("2027-03-01T00:00:00Z"))),
            Is.EqualTo(state));

    private static ReportEntry Entry(string name, string state, int? days = null, int id = 1, string kind = "team") =>
        new(kind, id, name, 1, null, state, days, null, null, 0, null);

    [Test]
    public void TC_TEAM_R29_01_the_longest_overdue_is_first_then_those_on_time_then_the_rest_apart()
    {
        var ordered = MeetingReport.Ordered(
        [
            Entry("Unset", "not_set"), Entry("Never", "does_not_meet"), Entry("Need", "when_needed"), Entry("Beta", "on_time"), Entry("alpha", "on_time"),
            Entry("Short", "overdue", 2), Entry("Long", "overdue", 20, kind: "group"), Entry("Also", "overdue", 2),
        ]);

        Assert.That(string.Join(' ', ordered.Select(e => e.Name)), Is.EqualTo("Long Also Short alpha Beta Need Never Unset"));
    }

    private static Mark Of(int meeting, int token, string? mark = "present", string invited = "by_team", params int[] standsIn) => new(meeting, token, invited, mark, standsIn);

    private static string Share(IReadOnlyDictionary<int, Share> shares, int token) =>
        shares.TryGetValue(token, out var s) ? $"{s.Present}/{s.Of} represented {s.Represented} not marked {s.NotMarked}" : "none";

    [Test]
    public void TC_TEAM_R31_01_a_share_is_present_out_of_the_meetings_invited_to_and_leaves_the_excused_out()
    {
        var shares = MeetingReport.Shares([Of(1, 1), Of(2, 1, "absent"), Of(3, 1, "excused"), Of(4, 1), Of(1, 2, "excused"), Of(1, 3, "present", "by_hand")]);

        Assert.That(Share(shares, 1), Is.EqualTo("2/3 represented 0 not marked 0"));
        Assert.That(Share(shares, 2), Is.EqualTo("0/0 represented 0 not marked 0"));
        Assert.That(Share(shares, 3), Is.EqualTo("1/1 represented 0 not marked 0"), "a guest added by hand was invited");
    }

    [TestCase("absent")]
    [TestCase("excused")]
    [TestCase(null)]
    public void TC_TEAM_R63_01_a_coordinator_whose_stand_in_came_is_represented_and_counts_as_present(string? mark)
    {
        var shares = MeetingReport.Shares([Of(1, 1, mark), Of(1, 2, "present", "by_team", 1), Of(2, 1, "absent"), Of(2, 2, "absent", "by_team", 1)]);

        Assert.That(Share(shares, 1), Is.EqualTo("1/2 represented 1 not marked 0"));
    }

    [Test]
    public void TC_TEAM_R65_01_who_was_not_marked_is_said_and_is_not_absent()
    {
        var shares = MeetingReport.Shares([Of(1, 1, null), Of(2, 1)]);

        Assert.That(Share(shares, 1), Is.EqualTo("1/1 represented 0 not marked 1"));
    }

    [Test]
    public void TC_TEAM_R64_01_who_came_uninvited_or_was_taken_off_is_in_no_share()
    {
        var shares = MeetingReport.Shares([Of(1, 1, "present", "uninvited"), Of(1, 2, null, "taken_off")]);

        Assert.That(Share(shares, 1), Is.EqualTo("none"));
        Assert.That(Share(shares, 2), Is.EqualTo("none"));
    }

    [Test]
    public void TC_TEAM_R39_02_who_was_taken_off_is_not_named_and_who_came_uninvited_is()
    {
        var came = MeetingReport.Attendance(
            [Of(1, 1, "absent"), Of(1, 2, "present", "by_team", 1), Of(1, 3, null, "taken_off"), Of(1, 4, "present", "uninvited"), Of(2, 1, "absent")]);

        Assert.That(
            string.Join(", ", came.Select(c => $"{c.MeetingId}:{c.Token} {c.Value} {c.Represented} {c.Uninvited}")),
            Is.EqualTo("1:1 absent True False, 1:2 present False False, 1:4 present False True, 2:1 absent False False"));
    }
}
