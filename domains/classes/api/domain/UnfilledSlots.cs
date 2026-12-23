namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The class dates behind the "not filled" figure, which is slots minus sessions and so has no dates of its own (issue 416). A session covers one slot: first one on its own date; then each session left over
/// covers the nearest uncovered slot, the earlier on a tie. So max(0, slots - sessions) dates remain, the figure. Two slots can fall on one day, and then that day can be listed twice.
/// </summary>
internal static class UnfilledSlots
{
    /// <summary>The slot dates no session covers, ascending.</summary>
    public static IReadOnlyList<DateOnly> Of(IEnumerable<DateOnly> slots, IEnumerable<DateOnly> sessionDays)
    {
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(sessionDays);
        var open = slots.Order().ToList();
        var leftOver = sessionDays.Order().Where(day => !open.Remove(day)).ToList();
        foreach (var day in leftOver.Take(open.Count))
        {
            // MinBy keeps the first of equals, and the list is ascending: the earlier slot wins a tie.
            open.Remove(open.MinBy(slot => Math.Abs(slot.DayNumber - day.DayNumber)));
        }

        return open;
    }
}
