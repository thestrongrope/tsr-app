using System.Globalization;
using NUnit.Framework;

namespace Tsr.Notifications.Api.Domain;

public sealed class ReminderDueTests
{
    private static DateTimeOffset Utc(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private static ReminderTiming Timing(int? weekday, string? time, string zone, bool enabled = true, bool scheduled = true) =>
        new(enabled, scheduled, weekday, time is null ? null : TimeOnly.Parse(time, CultureInfo.InvariantCulture), zone);

    // Thursday 2026-11-12, weekday 4, 18:00 in UTC.
    private static readonly ReminderTiming ThursdayEvening = Timing(4, "18:00", "UTC");

    [Test]
    public void A_slot_that_is_exactly_now_is_due()
    {
        var slot = ReminderDue.DueSlot(ThursdayEvening, Utc("2026-11-12T18:00:00Z"), null);

        Assert.That(slot, Is.EqualTo(Utc("2026-11-12T18:00:00Z")));
    }

    [Test]
    public void The_grace_is_two_hours_and_exactly_two_hours_is_still_due()
    {
        Assert.That(ReminderDue.DueSlot(ThursdayEvening, Utc("2026-11-12T20:00:00Z"), null), Is.EqualTo(Utc("2026-11-12T18:00:00Z")));
        Assert.That(ReminderDue.DueSlot(ThursdayEvening, Utc("2026-11-12T20:00:01Z"), null), Is.Null);
    }

    [Test]
    public void Before_the_slot_the_latest_slot_is_last_week_and_so_too_old()
    {
        Assert.That(ReminderDue.DueSlot(ThursdayEvening, Utc("2026-11-12T17:59:59Z"), null), Is.Null);
        Assert.That(ReminderDue.LatestSlot(ThursdayEvening, Utc("2026-11-12T17:59:59Z")), Is.EqualTo(Utc("2026-11-05T18:00:00Z")));
    }

    [Test]
    public void A_scheduled_run_started_at_or_after_the_slot_stops_a_second_start()
    {
        var now = Utc("2026-11-12T18:30:00Z");

        Assert.That(ReminderDue.DueSlot(ThursdayEvening, now, Utc("2026-11-12T17:59:59Z")), Is.Not.Null, "a run before the slot does not count");
        Assert.That(ReminderDue.DueSlot(ThursdayEvening, now, Utc("2026-11-12T18:00:00Z")), Is.Null, "at the slot counts");
        Assert.That(ReminderDue.DueSlot(ThursdayEvening, now, Utc("2026-11-12T18:05:00Z")), Is.Null);
    }

    [TestCase(false, true)]
    [TestCase(true, false)]
    public void A_reminder_that_is_off_or_not_scheduled_is_never_due(bool enabled, bool scheduled)
    {
        var timing = Timing(4, "18:00", "UTC", enabled, scheduled);

        Assert.That(ReminderDue.DueSlot(timing, Utc("2026-11-12T18:00:00Z"), null), Is.Null);
    }

    [TestCase(null, "18:00", "UTC")]
    [TestCase(0, "18:00", "UTC")]
    [TestCase(8, "18:00", "UTC")]
    [TestCase(4, null, "UTC")]
    [TestCase(4, "18:00", "Nowhere/Land")]
    [TestCase(4, "18:00", "")]
    public void No_day_no_time_or_an_unknown_zone_means_nothing_is_due_and_never_throws(int? weekday, string? time, string zone)
    {
        var timing = Timing(weekday, time, zone);

        Assert.That(ReminderDue.LatestSlot(timing, Utc("2026-11-12T18:00:00Z")), Is.Null);
        Assert.That(ReminderDue.DueSlot(timing, Utc("2026-11-12T18:00:00Z"), null), Is.Null);
    }

    [Test]
    public void Sunday_is_weekday_seven()
    {
        var sunday = Timing(7, "09:00", "UTC");

        Assert.That(ReminderDue.DueSlot(sunday, Utc("2026-11-15T09:10:00Z"), null), Is.EqualTo(Utc("2026-11-15T09:00:00Z")));
        Assert.That(ReminderDue.DueSlot(Timing(1, "09:00", "UTC"), Utc("2026-11-16T09:10:00Z"), null), Is.EqualTo(Utc("2026-11-16T09:00:00Z")), "Monday is 1");
    }

    [Test]
    public void The_slot_is_read_in_the_reminders_own_zone_without_daylight_saving()
    {
        // Monday 19:00 in Asia/Kolkata (UTC+5:30) is 13:30 UTC.
        var monday = Timing(1, "19:00", "Asia/Kolkata");

        Assert.That(ReminderDue.DueSlot(monday, Utc("2026-11-09T13:29:00Z"), null), Is.Null);
        Assert.That(ReminderDue.DueSlot(monday, Utc("2026-11-09T13:30:00Z"), null), Is.EqualTo(Utc("2026-11-09T13:30:00Z")));
    }

    [Test]
    public void A_zone_with_daylight_saving_keeps_its_wall_clock_time_across_the_change()
    {
        // New York clocks went back on Sunday 2026-11-01. Monday 13:00 is 17:00 UTC before it and 18:00 UTC after it.
        var monday = Timing(1, "13:00", "America/New_York");

        Assert.That(ReminderDue.DueSlot(monday, Utc("2026-10-26T17:30:00Z"), null), Is.EqualTo(Utc("2026-10-26T17:00:00Z")));
        Assert.That(ReminderDue.DueSlot(monday, Utc("2026-11-02T18:30:00Z"), null), Is.EqualTo(Utc("2026-11-02T18:00:00Z")));
        Assert.That(ReminderDue.DueSlot(monday, Utc("2026-11-02T17:30:00Z"), null), Is.Null, "12:30 local is before the slot");
    }

    [Test]
    public void A_wall_time_the_clocks_skip_lands_forward_as_PHP_setTime_does()
    {
        // 02:30 on Sunday 2027-03-14 does not exist in New York (02:00 jumps to 03:00): it reads as 03:30 EDT, 07:30 UTC.
        var sunday = Timing(7, "02:30", "America/New_York");

        Assert.That(ReminderDue.LatestSlot(sunday, Utc("2027-03-14T07:45:00Z")), Is.EqualTo(Utc("2027-03-14T07:30:00Z")));
    }

    [Test]
    public void A_week_is_seven_wall_clock_days_so_the_slot_after_the_change_is_found_from_the_new_week()
    {
        // From Sunday 2026-11-01 05:30 UTC (01:30 EDT, before the change) the latest Sunday 00:30 slot is that same morning.
        var sunday = Timing(7, "00:30", "America/New_York");

        Assert.That(ReminderDue.LatestSlot(sunday, Utc("2026-11-01T05:30:00Z")), Is.EqualTo(Utc("2026-11-01T04:30:00Z")));
    }
}
