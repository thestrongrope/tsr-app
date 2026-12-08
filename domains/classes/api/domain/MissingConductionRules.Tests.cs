using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

/// <summary>PHP <c>api_conduction_report.php</c>: the window, and the dates a class's teacher has recorded nothing for.</summary>
[TestFixture]
public sealed class MissingConductionRulesTests
{
    private static readonly DateOnly Monday = new(2025, 12, 1);
    private static readonly DateOnly Early = new(2000, 1, 1);

    private static int[] Ids(params int[] ids) => ids;

    private static MissingConductionRules.Session Held(DateOnly on) => new(on, true, null);

    private static MissingConductionRules.Session Off(DateOnly on, string? reason) => new(on, false, reason);

    private static IReadOnlyList<DateOnly> Missing(int[] days, DateOnly start, DateOnly end, DateOnly classStart, params MissingConductionRules.Session[] sessions) =>
        MissingConductionRules.MissingDates(days, start, end, classStart, sessions);

    [Test]
    public void Every_scheduled_weekday_of_the_window_with_no_record_is_missing()
    {
        // Monday 1 Dec to Sunday 14 Dec, a class on Mondays (1) and Thursdays (4).
        var missing = Missing([1, 4], Monday, Monday.AddDays(13), Early);

        Assert.That(missing, Is.EqualTo(new[] { Monday, Monday.AddDays(3), Monday.AddDays(7), Monday.AddDays(10) }));
    }

    [Test]
    public void Sunday_is_day_7_and_Monday_is_day_1()
    {
        var sunday = Monday.AddDays(6);

        Assert.That(Missing([7], Monday, sunday, Early), Is.EqualTo(new[] { sunday }));
        Assert.That(Missing([1], Monday, sunday, Early), Is.EqualTo(new[] { Monday }));
    }

    [Test]
    public void A_record_on_the_exact_date_covers_it_whatever_it_says()
    {
        var missing = Missing([1], Monday, Monday.AddDays(7), Early, Off(Monday, null), Held(Monday.AddDays(7)));

        Assert.That(missing, Is.Empty);
    }

    [Test]
    public void A_conducted_record_on_another_day_of_the_same_iso_week_covers_the_date()
    {
        var missing = Missing([1], Monday, Monday, Early, Held(Monday.AddDays(2)));

        Assert.That(missing, Is.Empty);
    }

    [Test]
    public void A_not_conducted_record_with_a_reason_on_another_day_of_the_week_covers_the_date()
    {
        var missing = Missing([1], Monday, Monday, Early, Off(Monday.AddDays(2), "Eid"));

        Assert.That(missing, Is.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("0")]
    public void A_not_conducted_record_with_no_reason_on_another_day_does_not_cover_the_date(string? reason)
    {
        var missing = Missing([1], Monday, Monday, Early, Off(Monday.AddDays(2), reason));

        Assert.That(missing, Is.EqualTo(new[] { Monday }));
    }

    [Test]
    public void A_record_in_another_week_covers_nothing()
    {
        var missing = Missing([1], Monday, Monday, Early, Held(Monday.AddDays(-1)), Held(Monday.AddDays(7)));

        Assert.That(missing, Is.EqualTo(new[] { Monday }));
    }

    [Test]
    public void The_iso_week_crosses_the_year_boundary()
    {
        // 2024-12-30 (Monday) and 2025-01-02 (Thursday) are both in ISO week 2025-W01.
        var monday = new DateOnly(2024, 12, 30);

        Assert.That(Missing([1], monday, monday, Early, Held(new DateOnly(2025, 1, 2))), Is.Empty);
        Assert.That(Missing([1], monday, monday, Early, Held(new DateOnly(2024, 12, 28))), Is.EqualTo(new[] { monday }));
    }

    [Test]
    public void Dates_before_the_class_started_are_not_expected()
    {
        var missing = Missing([1], Monday, Monday.AddDays(14), Monday.AddDays(8));

        Assert.That(missing, Is.EqualTo(new[] { Monday.AddDays(14) }));
    }

    [Test]
    public void A_class_that_starts_on_a_scheduled_day_expects_that_day()
    {
        Assert.That(Missing([1], Monday, Monday.AddDays(7), Monday.AddDays(7)), Is.EqualTo(new[] { Monday.AddDays(7) }));
    }

    [Test]
    public void The_end_date_is_expected_and_a_start_after_the_end_expects_nothing()
    {
        Assert.That(Missing([1], Monday, Monday, Early), Is.EqualTo(new[] { Monday }));
        Assert.That(Missing([1], Monday.AddDays(1), Monday, Early), Is.Empty);
    }

    [Test]
    public void A_class_with_no_schedule_expects_nothing()
    {
        Assert.That(Missing([], Monday, Monday.AddDays(13), Early), Is.Empty);
    }

    [Test]
    public void The_default_window_ends_leeway_days_before_today_and_starts_three_weeks_before_today()
    {
        var (window, refusal) = MissingConductionRules.Window(new DateOnly(2026, 12, 8), 3, null, null);

        Assert.That(refusal, Is.Null);
        Assert.That(window, Is.EqualTo(new MissingConductionRules.DateWindow(new DateOnly(2026, 11, 17), new DateOnly(2026, 12, 5))));
    }

    [Test]
    public void Given_dates_replace_the_defaults_one_by_one()
    {
        var today = new DateOnly(2026, 12, 8);

        Assert.That(MissingConductionRules.Window(today, 3, "2026-11-01", null).Window, Is.EqualTo(new MissingConductionRules.DateWindow(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 5))));
        Assert.That(MissingConductionRules.Window(today, 3, null, "2026-11-30").Window, Is.EqualTo(new MissingConductionRules.DateWindow(new DateOnly(2026, 11, 17), new DateOnly(2026, 11, 30))));
        Assert.That(MissingConductionRules.Window(today, 3, "", "").Window, Is.EqualTo(new MissingConductionRules.DateWindow(new DateOnly(2026, 11, 17), new DateOnly(2026, 12, 5))));
    }

    [TestCase("2026-13-45", null)]
    [TestCase("yesterday", null)]
    [TestCase(null, "2026-02-30")]
    [TestCase("2025-01-01", "2026-12-31")]
    public void A_date_that_is_not_a_day_or_a_window_over_a_year_is_refused(string? from, string? to)
    {
        var (window, refusal) = MissingConductionRules.Window(new DateOnly(2026, 12, 8), 3, from, to);

        Assert.That(window, Is.Null);
        Assert.That(refusal, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public void A_from_after_the_to_is_an_empty_window_not_a_refusal_as_in_PHP()
    {
        var (window, refusal) = MissingConductionRules.Window(new DateOnly(2026, 12, 8), 3, "2026-12-01", "2026-11-01");

        Assert.That(refusal, Is.Null);
        Assert.That(window, Is.EqualTo(new MissingConductionRules.DateWindow(new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 1))));
        Assert.That(MissingConductionRules.MissingDates([1], window!.Start, window.End, Early, []), Is.Empty);
    }

    [TestCase(-1, true)]
    [TestCase(0, false)]
    [TestCase(3650, false)]
    [TestCase(3651, true)]
    public void Leeway_is_bounded_so_the_date_cannot_overflow(int leeway, bool refused) =>
        Assert.That(MissingConductionRules.Window(new DateOnly(2026, 12, 8), leeway, null, null).Refusal is not null, Is.EqualTo(refused));

    [TestCase(null, 3)]
    [TestCase("", 0)]
    [TestCase("5", 5)]
    [TestCase("5days", 5)]
    [TestCase("abc", 0)]
    [TestCase("-2", -2)]
    public void Leeway_text_is_read_as_PHP_casts_it_to_int_and_absent_is_three(string? text, int expected) =>
        Assert.That(MissingConductionRules.LeewayOf(text), Is.EqualTo(expected));

    [Test]
    public void Gender_is_ladies_only_for_the_exact_word_else_gents()
    {
        Assert.That(MissingConductionRules.GenderOf("ladies"), Is.EqualTo(2));
        Assert.That(MissingConductionRules.GenderOf("gents"), Is.EqualTo(1));
        Assert.That(MissingConductionRules.GenderOf(null), Is.EqualTo(1));
        Assert.That(MissingConductionRules.GenderOf("Ladies"), Is.EqualTo(1));
    }

    [Test]
    public void Levels_are_matched_by_upper_case_name_unknown_ones_dropped_and_none_matched_means_all()
    {
        var levels = new Dictionary<string, int> { ["SALMAN"] = 1, ["ABUZAR"] = 2, ["MIQDAD"] = 3 };

        Assert.That(MissingConductionRules.LevelIds(levels, "salman, miqdad ,nobody"), Is.EqualTo(Ids(1, 3)));
        Assert.That(MissingConductionRules.LevelIds(levels, "nobody"), Is.EqualTo(Ids(1, 2, 3)));
        Assert.That(MissingConductionRules.LevelIds(levels, null), Is.EqualTo(Ids(1, 2, 3)));
        Assert.That(MissingConductionRules.LevelIds(levels, string.Empty), Is.EqualTo(Ids(1, 2, 3)));
    }
}
