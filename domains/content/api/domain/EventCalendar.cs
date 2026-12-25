using System.Text.Json.Serialization;

namespace Tsr.Content.Api.Domain;

// The event calendar as GET /calendar answers it and as content.event_calendar keeps it (spec/api.yaml, EventCalendarResponse).
// The source publishes the same with a version number (EventCalendarList). Every member is required: a missing one is not read, nor a null one but Hijri. Only Mark may be left out, and then it is left out of the answer too.

internal sealed record EventCalendarList(int Version, List<OfferedCalendar> Calendars, List<CalendarEvent> Events);

internal sealed record EventCalendar(List<OfferedCalendar> Calendars, List<CalendarEvent> Events);

internal sealed record OfferedCalendar(string Id, string Name, string Kind, bool FollowedByDefault, List<MonthStart> MonthStarts);

internal sealed record MonthStart(int Year, int Month, DateOnly StartsOn);

internal sealed record CalendarEvent(
    string Id,
    string Title,
    string Kind,
    HijriDate? Hijri,
    List<EventDate> Dates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Mark = null);

internal sealed record HijriDate(int Year, int Month, int Day);

internal sealed record EventDate(string Calendar, DateOnly Date);
