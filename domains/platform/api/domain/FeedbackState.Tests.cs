using NUnit.Framework;
using Tsr.Platform.Api.Domain;

namespace Tsr.Platform.Api.Tests.Domain;

public sealed class FeedbackStateTests
{
    // TC-FEEDBACK-R55-01
    [TestCase(false, false, "received")]
    [TestCase(false, true, "in_progress")]
    [TestCase(true, false, "closed")]
    [TestCase(true, true, "closed")]
    public void A_handled_item_is_closed_whether_or_not_work_had_started(bool handled, bool started, string state)
    {
        var at = new DateTimeOffset(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);

        Assert.That(FeedbackState.Of(handled ? at : null, started ? at : null), Is.EqualTo(state));
    }
}
