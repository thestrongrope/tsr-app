using System.Globalization;
using NUnit.Framework;

namespace Tsr.Notifications.Api.Domain;

public sealed class ReminderWindowTests
{
    private static DateOnly Day(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    [Test]
    public void A_reminder_that_never_completed_covers_ten_days_ending_leeway_days_ago()
    {
        var window = ReminderWindow.For(Day("2026-11-12"), leewayDays: 3, lastTo: null);

        // to = today - leeway; from = to - 9.
        Assert.That(window, Is.EqualTo(new SendWindow(Day("2026-10-31"), Day("2026-11-09"))));
    }

    [Test]
    public void A_last_window_that_ended_just_before_the_standard_start_leaves_the_standard_window()
    {
        // lastTo + 1 = 2026-11-01 is after the standard start (2026-10-31): the earlier of the two wins, which is the standard.
        var window = ReminderWindow.For(Day("2026-11-12"), 3, Day("2026-10-31"));

        Assert.That(window!.Value.From, Is.EqualTo(Day("2026-10-31")));
    }

    [Test]
    public void Skipped_weeks_extend_the_window_back_to_the_day_after_the_last_one()
    {
        var window = ReminderWindow.For(Day("2026-11-12"), 3, Day("2026-10-10"));

        Assert.That(window, Is.EqualTo(new SendWindow(Day("2026-10-11"), Day("2026-11-09"))));
    }

    [Test]
    public void A_same_week_rerun_covers_the_same_days_again()
    {
        var window = ReminderWindow.For(Day("2026-11-12"), 3, Day("2026-11-09"));

        Assert.That(window, Is.EqualTo(new SendWindow(Day("2026-10-31"), Day("2026-11-09"))));
    }

    [Test]
    public void Leeway_zero_ends_today()
    {
        Assert.That(ReminderWindow.For(Day("2026-11-12"), 0, null)!.Value.To, Is.EqualTo(Day("2026-11-12")));
    }

    [Test]
    public void A_last_window_that_ends_in_the_future_still_gives_the_standard_window_because_the_formula_never_leaves_none()
    {
        // from = min(to - 9, lastTo + 1) is never after to, so "no window" is a guard the formula cannot reach today (window.js).
        Assert.That(ReminderWindow.For(Day("2026-11-12"), 3, Day("2026-11-20")), Is.EqualTo(new SendWindow(Day("2026-10-31"), Day("2026-11-09"))));
    }

    [Test]
    public void The_guard_gives_no_window_when_the_start_is_after_the_end()
    {
        Assert.That(ReminderWindow.Between(Day("2026-11-10"), Day("2026-11-09")), Is.Null);
        Assert.That(ReminderWindow.Between(Day("2026-11-09"), Day("2026-11-09")), Is.EqualTo(new SendWindow(Day("2026-11-09"), Day("2026-11-09"))));
    }

    [Test]
    public void Dates_cross_month_and_year_ends_without_a_daylight_shift()
    {
        var window = ReminderWindow.For(Day("2027-01-03"), 5, null);

        Assert.That(window, Is.EqualTo(new SendWindow(Day("2026-12-20"), Day("2026-12-29"))));
    }

    [Test]
    public void Today_is_the_reminders_local_day()
    {
        // 2026-11-12 20:00 UTC is already the 13th in Asia/Kolkata and still the 12th in America/New_York.
        var now = DateTimeOffset.Parse("2026-11-12T20:00:00Z", CultureInfo.InvariantCulture);

        Assert.That(ReminderWindow.Today(now, "Asia/Kolkata"), Is.EqualTo(Day("2026-11-13")));
        Assert.That(ReminderWindow.Today(now, "America/New_York"), Is.EqualTo(Day("2026-11-12")));
    }

    [Test]
    public void An_unknown_zone_is_a_run_problem_with_a_clear_text()
    {
        var error = Assert.Throws<RunProblem>(() => ReminderWindow.Today(DateTimeOffset.UtcNow, "Nowhere/Land"))!;

        Assert.That(error.Message, Does.Contain("time zone"));
    }
}
