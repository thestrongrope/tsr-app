namespace Tsr.Content.Api.Domain;

// The event calendar as GET /calendar answers it and as content.event_calendar keeps it (spec/api.yaml, EventCalendarResponse).
// The source publishes the same with a version number (EventCalendarList). Every member is required: a missing or null one is not read.

internal sealed record EventCalendarList(int Version, List<MonthStart> MonthStarts, List<CalendarEvent> Events);

internal sealed record EventCalendar(List<MonthStart> MonthStarts, List<CalendarEvent> Events);

internal sealed record MonthStart(int Year, int Month, DateOnly StartsOn);

internal sealed record CalendarEvent(string Id, string Title, string Kind, DateOnly Date, HijriDate Hijri, List<CalendarSource> Sources);

internal sealed record HijriDate(int Year, int Month, int Day);

internal sealed record CalendarSource(string Name, List<DateOnly> Dates);
