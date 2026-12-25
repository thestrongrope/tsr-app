using System.Globalization;
using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class LateFormsTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private static LateForms.LateForm? Of(string filledAt, string? zone) =>
        LateForms.Of(new LateForms.Filed(5, Monday, DateTimeOffset.Parse(filledAt, CultureInfo.InvariantCulture)), zone);

    [Test]
    public void TC_REP_R43_01_a_form_filled_more_than_three_days_after_its_class_is_late()
    {
        Assert.That(Of("2026-12-10T12:00:00Z", null), Is.Null);
        Assert.That(Of("2026-12-11T12:00:00Z", null), Is.EqualTo(new LateForms.LateForm(5, Monday, new DateOnly(2026, 12, 11), 4)));
    }

    // Late (the filled day) or not (null), near midnight.
    [TestCase("2026-12-10T19:00:00Z", "Asia/Kolkata", "2026-12-11")]
    [TestCase("2026-12-10T18:00:00Z", "Asia/Kolkata", null)]
    [TestCase("2026-12-11T03:00:00Z", "America/New_York", null)]
    [TestCase("2026-12-11T06:00:00Z", "America/New_York", "2026-12-11")]
    [TestCase("2026-12-10T19:00:00Z", "Mars/Base", null)]
    [TestCase("2026-12-11T03:00:00Z", "Mars/Base", "2026-12-11")]
    [TestCase("2026-12-10T19:00:00Z", "../../etc/passwd", null)]
    [TestCase("2026-12-10T19:00:00Z", "", null)]
    [TestCase("2026-12-11T03:00:00Z", null, "2026-12-11")]
    public void TC_REP_R43_02_the_day_of_filling_is_the_local_day_of_the_class_else_the_utc_day(string filledAt, string? zone, string? filledDay) =>
        Assert.That(Of(filledAt, zone)?.Filled.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Is.EqualTo(filledDay));
}
