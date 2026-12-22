namespace Tsr.Content.Api.Domain;

/// <summary>Whether a list the source published can be accepted (CAL-R8). The whole list is checked: one fault refuses all of it, with a fixed phrase that names no content.</summary>
internal static class EventCalendarRules
{
    public const int MaxEvents = 2000;

    private const int MaxTitleLength = 300;

    private const int MaxKindLength = 20;

    /// <summary>The first fault of the list, or null when there is none.</summary>
    public static string? Fault(EventCalendarList list)
    {
        if (list.Version != 1)
        {
            return "version is not 1";
        }

        if (list.Events.Count == 0 || list.MonthStarts.Count == 0)
        {
            return "a list is empty";
        }

        return list.Events.Count > MaxEvents
            ? "over 2000 events"
            : EventsFault(list.Events) ?? MonthStartsFault(list.MonthStarts);
    }

    private static string? EventsFault(List<CalendarEvent> events)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var one in events)
        {
            if (one is null || !IsValid(one))
            {
                return "an event is not valid";
            }

            if (string.IsNullOrWhiteSpace(one.Id) || HasNul(one.Id) || !ids.Add(one.Id))
            {
                return "a blank or repeated event id";
            }
        }

        return null;
    }

    private static bool IsValid(CalendarEvent one) =>
        IsText(one.Title, MaxTitleLength)
        && IsText(one.Kind, MaxKindLength)
        && IsMonth(one.Hijri.Month)
        && one.Hijri.Day is >= 1 and <= 30
        && one.Sources.All(source => source is not null && IsText(source.Name, MaxTitleLength));

    private static string? MonthStartsFault(List<MonthStart> starts)
    {
        if (starts.Any(start => start is null || !IsMonth(start.Month)))
        {
            return "a month start is not valid";
        }

        var ordered = starts.OrderBy(MonthNumber).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            var months = MonthNumber(ordered[i]) - MonthNumber(ordered[i - 1]);
            if (months == 0)
            {
                return "a month start is repeated";
            }

            // Only neighbouring months say how long a month was: a month with no published start leaves a gap.
            var days = ordered[i].StartsOn.DayNumber - ordered[i - 1].StartsOn.DayNumber;
            if (months == 1 && days is not (29 or 30))
            {
                return "a month is not 29 or 30 days";
            }
        }

        return null;
    }

    private static long MonthNumber(MonthStart start) => (start.Year * 12L) + start.Month;

    private static bool IsMonth(int month) => month is >= 1 and <= 12;

    private static bool IsText(string text, int maxLength) => !string.IsNullOrWhiteSpace(text) && text.Length <= maxLength && !HasNul(text);

    // PostgreSQL's jsonb refuses a NUL character, so it is a fault of the list and not of the write.
    private static bool HasNul(string text) => text.Contains('\0', StringComparison.Ordinal);
}
