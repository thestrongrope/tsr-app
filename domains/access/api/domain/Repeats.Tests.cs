using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

public sealed class RepeatsTests
{
    private static string Dates(string first, string every, string until) =>
        string.Join(' ', Repeats.Dates(DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture), every, DateOnly.Parse(until, System.Globalization.CultureInfo.InvariantCulture))
            .Select(d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));

    [Test]
    public void TC_R22_01_weekly_and_fortnightly_dates_run_to_the_end_date_and_not_past_it()
    {
        Assert.That(Dates("2027-03-01", "weekly", "2027-03-22"), Is.EqualTo("2027-03-01 2027-03-08 2027-03-15 2027-03-22"));
        Assert.That(Dates("2027-03-01", "fortnightly", "2027-03-28"), Is.EqualTo("2027-03-01 2027-03-15"));
    }

    [Test]
    public void TC_R22_01_monthly_keeps_the_weekday_of_the_month()
    {
        // The second Tuesday.
        Assert.That(Dates("2027-03-09", "monthly", "2027-06-08"), Is.EqualTo("2027-03-09 2027-04-13 2027-05-11 2027-06-08"));
    }

    [Test]
    public void TC_R22_01_a_fifth_weekday_is_the_last_one_where_a_month_has_four()
    {
        Assert.That(Dates("2027-03-29", "monthly", "2027-05-31"), Is.EqualTo("2027-03-29 2027-04-26 2027-05-31"));
    }

    [Test]
    public void TC_R22_01_a_year_of_weeks_is_53_dates_at_most() =>
        Assert.That(Dates("2027-03-01", "weekly", "2028-03-01"), Has.Length.EqualTo((53 * 11) - 1));

    [TestCase("2027-03-27", "Europe/London")]
    [TestCase("2027-10-30", "America/New_York")]
    public void TC_R22_01_the_local_time_is_kept_across_a_change_of_the_clocks(string first, string zone)
    {
        var where = WallClock.Zone(zone)!;
        var from = DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture);

        var instants = Repeats.Dates(from, "weekly", from.AddDays(21)).Select(d => WallClock.At(d.ToDateTime(new TimeOnly(22, 0)), where)).ToList();

        Assert.That(instants.Select(i => WallClock.Local(i, where).Hour), Is.All.EqualTo(22));
        Assert.That(instants.Select(i => i.Offset).Distinct().Count(), Is.EqualTo(2));
    }

    [TestCase("weekly", true)]
    [TestCase("fortnightly", true)]
    [TestCase("monthly", true)]
    [TestCase("daily", false)]
    public void TC_R22_01_only_the_three_repeats_exist(string every, bool known) => Assert.That(Repeats.IsEvery(every), Is.EqualTo(known));
}
