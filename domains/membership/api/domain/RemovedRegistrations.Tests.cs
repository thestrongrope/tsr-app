using NUnit.Framework;

namespace Tsr.Membership.Api.Domain;

/// <summary>REGCAT-R9: the time between joining and leaving, stated one way, and never guessed.</summary>
public sealed class RemovedRegistrationsTests
{
    [TestCase("2025-01-01", "2025-05-23", 142)]
    [TestCase("2025-03-05", "2025-03-05", 0)]
    [TestCase("2024-02-28", "2024-03-01", 2)]
    [TestCase("2025-03-06", "2025-03-05", null)]
    [TestCase(null, "2025-03-05", null)]
    public void Days_are_whole_days_and_unknown_without_a_usable_joined_date_TC_REGCAT_R9_01(string? joined, string left, int? expected)
    {
        Assert.That(RemovedRegistrations.Days(joined, left), Is.EqualTo(expected));
    }

    [TestCase(null, "Unknown")]
    [TestCase(0, "0 days")]
    [TestCase(1, "1 day")]
    [TestCase(142, "142 days")]
    public void The_time_reads_as_the_screen_shows_it_TC_REGCAT_R9_02(int? days, string expected)
    {
        Assert.That(RemovedRegistrations.TimeText(days), Is.EqualTo(expected));
    }
}
