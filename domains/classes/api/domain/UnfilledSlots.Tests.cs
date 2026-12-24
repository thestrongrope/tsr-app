using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class UnfilledSlotsTests
{
    private static DateOnly[] Days(params int[] days) => [.. days.Select(d => new DateOnly(2026, 11, d))];

    [Test]
    public void A_session_covers_the_slot_of_its_own_date() =>
        Assert.That(UnfilledSlots.Of(Days(2, 9, 16), Days(9)), Is.EqualTo(Days(2, 16)));

    [Test]
    public void A_session_of_another_day_covers_the_nearest_uncovered_slot() =>
        Assert.That(UnfilledSlots.Of(Days(2, 9, 16), Days(12)), Is.EqualTo(Days(2, 16)));

    [Test]
    public void The_earlier_slot_is_covered_on_a_tie() =>
        Assert.That(UnfilledSlots.Of(Days(2, 8), Days(5)), Is.EqualTo(Days(8)));

    [Test]
    public void Same_date_sessions_are_matched_before_any_other_session_takes_a_slot() =>
        Assert.That(UnfilledSlots.Of(Days(2, 9, 16), Days(8, 9)), Is.EqualTo(Days(16)));

    [Test]
    public void The_second_of_two_sessions_on_one_date_covers_the_nearest_other_slot() =>
        Assert.That(UnfilledSlots.Of(Days(2, 9, 16), Days(9, 9)), Is.EqualTo(Days(16)));

    [Test]
    public void More_sessions_than_slots_leave_nothing() =>
        Assert.That(UnfilledSlots.Of(Days(2, 9), Days(2, 3, 4, 5)), Is.Empty);

    [Test]
    public void Two_slots_on_one_day_are_two_slots()
    {
        Assert.That(UnfilledSlots.Of(Days(2, 2, 9), Days(2)), Is.EqualTo(Days(2, 9)));
        Assert.That(UnfilledSlots.Of(Days(2, 2), []), Is.EqualTo(Days(2, 2)));
    }

    [Test]
    public void The_days_come_out_ascending_whatever_order_they_go_in() =>
        Assert.That(UnfilledSlots.Of(Days(23, 2, 16, 9), Days(24, 1)), Is.EqualTo(Days(9, 16)));
}
