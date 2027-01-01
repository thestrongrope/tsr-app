using NUnit.Framework;

namespace Tsr.Shared.Api.Tests;

public sealed class WallClockTests
{
    [Test]
    public void A_wall_time_the_clocks_skip_lands_forward_on_the_same_offset()
    {
        var zone = WallClock.Zone("America/New_York")!;
        var moment = WallClock.At(new DateTime(2026, 3, 8, 2, 30, 0), zone);
        Assert.That(moment.UtcDateTime, Is.EqualTo(new DateTime(2026, 3, 8, 7, 30, 0, DateTimeKind.Utc)));
        Assert.That(moment.Hour, Is.EqualTo(3));
    }

    [Test]
    public void A_wall_time_that_happens_twice_is_the_first()
    {
        var zone = WallClock.Zone("America/New_York")!;
        var moment = WallClock.At(new DateTime(2026, 11, 1, 1, 30, 0), zone);
        Assert.That(moment.UtcDateTime, Is.EqualTo(new DateTime(2026, 11, 1, 5, 30, 0, DateTimeKind.Utc)));
    }

    [TestCase("Not/AZone")]
    [TestCase("../etc/passwd")]
    [TestCase("")]
    public void An_unknown_zone_is_refused(string name) => Assert.That(WallClock.Zone(name), Is.Null);
}
