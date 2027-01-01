using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

public sealed class MeetingLookupsTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 3, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Test]
    public void TC_MEET_Q2_one_member_turns_at_most_100_numbers_into_names_in_a_day()
    {
        var clock = new Clock();
        var limit = new MemberRateLimit(clock);
        for (var i = 0; i < 100; i++)
        {
            Assert.That(MeetingLookups.Refuse(limit, 1), Is.Null, $"lookup {i + 1}");
            clock.Now = clock.Now.AddSeconds(10);
        }

        Assert.That(MeetingLookups.Refuse(limit, 1), Is.EqualTo(new Refusal(429, "Too many lookups today. Please try again tomorrow.")));
        Assert.That(MeetingLookups.Refuse(limit, 2), Is.Null, "another member has a count of their own");
        clock.Now = clock.Now.AddDays(1);
        Assert.That(MeetingLookups.Refuse(limit, 1), Is.Null);
    }
}
