namespace Tsr.Content.Api.Domain;

/// <summary>Whether a list the source published can be accepted (CAL-R8). The whole list is checked: one fault refuses all of it, with a fixed phrase that names no content.</summary>
internal static class EventCalendarRules
{
    public const int MaxEvents = 2000;

    private const int MaxCalendars = 20;

    private const int MaxIdLength = 50;

    // For a calendar's name and an event's title.
    private const int MaxTitleLength = 300;

    // For a kind and an event's mark.
    private const int MaxKindLength = 20;

    // Ten years of months: the app works through every start of a followed calendar.
    private const int MaxMonthStarts = 120;

    private const int MaxDatesPerEvent = 40;

    // Longer than a calendar's id: the source's event ids are.
    private const int MaxEventIdLength = 200;

    private const string PrintedKind = "printed";

    /// <summary>The first fault of the list, or null when there is none.</summary>
    public static string? Fault(EventCalendarList list)
    {
        if (list.Version != 1)
        {
            return "version is not 1";
        }

        return SizeFault(list) ?? CalendarsFault(list.Calendars) ?? EventsFault(list.Events, list.Calendars) ?? PrintedFault(list);
    }

    private static string? SizeFault(EventCalendarList list)
    {
        if (list.Calendars.Count == 0 || list.Events.Count == 0)
        {
            return "a list is empty";
        }

        if (list.Events.Count > MaxEvents)
        {
            return "over 2000 events";
        }

        return list.Calendars.Count > MaxCalendars ? "over 20 calendars" : null;
    }

    private static string? CalendarsFault(List<OfferedCalendar> calendars)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var one in calendars)
        {
            if (one is null || !IsValid(one))
            {
                return "a calendar is not valid";
            }

            if (string.IsNullOrWhiteSpace(one.Id) || !ids.Add(one.Id) || string.IsNullOrWhiteSpace(one.Name) || !names.Add(one.Name))
            {
                return "a blank or repeated calendar id or name";
            }

            var fault = MonthStartsFault(one.MonthStarts);
            if (fault is not null)
            {
                return fault;
            }
        }

        return null;
    }

    // Blank ids and names have their own phrase, with the repeated ones.
    private static bool IsValid(OfferedCalendar one) =>
        one.Id.Length <= MaxIdLength && !HasUnsafeCharacter(one.Id)
        && one.Name.Length <= MaxTitleLength && !HasUnsafeCharacter(one.Name)
        && IsText(one.Kind, MaxKindLength);

    private static string? MonthStartsFault(List<MonthStart> starts)
    {
        if (starts.Count > MaxMonthStarts)
        {
            return "over 120 month starts in a calendar";
        }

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

            // A month has 29 or 30 days, also each month between two starts that has none published. Neighbours in order are enough: their bounds add up.
            var days = ordered[i].StartsOn.DayNumber - ordered[i - 1].StartsOn.DayNumber;
            if (days < 29 * months || days > 30 * months)
            {
                return "month starts are not 29 or 30 days a month";
            }
        }

        return null;
    }

    private static string? EventsFault(List<CalendarEvent> events, List<OfferedCalendar> calendars)
    {
        var kinds = calendars.ToDictionary(calendar => calendar.Id, calendar => calendar.Kind, StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var one in events)
        {
            if (one is null || !IsValid(one, kinds))
            {
                return "an event is not valid";
            }

            if (string.IsNullOrWhiteSpace(one.Id) || !ids.Add(one.Id))
            {
                return "a blank or repeated event id";
            }
        }

        return null;
    }

    // A blank id has its own phrase, with the repeated ones.
    private static bool IsValid(CalendarEvent one, Dictionary<string, string> kinds) =>
        one.Id.Length <= MaxEventIdLength && !HasUnsafeCharacter(one.Id)
        && IsText(one.Title, MaxTitleLength)
        && IsText(one.Kind, MaxKindLength)
        && (one.Mark is null || IsText(one.Mark, MaxKindLength))
        && AreDates(one.Dates, kinds)
        && IsHijri(one, kinds);

    private static bool AreDates(List<EventDate> dates, Dictionary<string, string> kinds) =>
        dates.Count is > 0 and <= MaxDatesPerEvent
        && dates.All(date => date is not null && kinds.ContainsKey(date.Calendar))
        && dates.Distinct().Count() == dates.Count;

    // A date in a printed calendar needs the Hijri date, which a member's shift of a month goes by.
    private static bool IsHijri(CalendarEvent one, Dictionary<string, string> kinds) =>
        one.Hijri is null
            ? one.Dates.All(date => kinds[date.Calendar] != PrintedKind)
            : IsMonth(one.Hijri.Month) && one.Hijri.Day is >= 1 and <= 30;

    private static string? PrintedFault(EventCalendarList list)
    {
        var printed = list.Calendars.Where(calendar => calendar.Kind == PrintedKind).ToList();
        var defaults = printed.Where(calendar => calendar.FollowedByDefault).ToList();
        if (defaults.Count > 1)
        {
            return "more than one default printed calendar";
        }

        return defaults.Any(calendar => calendar.MonthStarts.Count > 0) ? null : "no default printed calendar with a month start";
    }

    private static long MonthNumber(MonthStart start) => (start.Year * 12L) + start.Month;

    private static bool IsMonth(int month) => month is >= 1 and <= 12;

    private static bool IsText(string text, int maxLength) => !string.IsNullOrWhiteSpace(text) && text.Length <= maxLength && !HasUnsafeCharacter(text);

    // Control characters (NUL among them, which PostgreSQL's jsonb refuses), line separators and the characters that turn
    // the direction of text. The zero-width joiners of Urdu and Persian are not among them.
    private static bool HasUnsafeCharacter(string text) =>
        text.Any(c => char.IsControl(c) || c is (>= '\u2028' and <= '\u202E') or (>= '\u2066' and <= '\u2069'));
}
