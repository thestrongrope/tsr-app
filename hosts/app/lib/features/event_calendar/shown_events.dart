import 'calendar_choices_store.dart';
import 'event_calendar_models.dart';

/// One calendar that puts an event on a shown date, with the date it prints.
class ShownSource {
  const ShownSource(this.calendar, this.printed);

  final OfferedCalendar calendar;
  final DateTime printed;
}

/// An event on one day, as this member sees it.
class ShownEvent {
  const ShownEvent(this.event, this.date, this.sources);

  final ListedEvent event;
  final DateTime date;

  /// In the published order of the calendars.
  final List<ShownSource> sources;

  /// Whether the member's own shift put it here for any of its calendars.
  bool get moved => sources.any((source) => source.printed != date);
}

int _shiftDays(
  List<MonthShift> shifts,
  OfferedCalendar calendar,
  int year,
  int month,
) {
  if (calendar.kind != CalendarKind.printed) return 0;
  for (final shift in shifts) {
    if (shift.isFor(calendar.id, year, month)) return shift.days;
  }
  return 0;
}

DateTime _addDays(DateTime date, int days) =>
    DateTime.utc(date.year, date.month, date.day + days);

/// [calendar]'s month starts with the member's shifts applied.
List<HijriMonthStart> shiftedStarts(
  OfferedCalendar calendar,
  List<MonthShift> shifts,
) => [
  for (final start in calendar.monthStarts)
    HijriMonthStart(
      start.year,
      start.month,
      _addDays(
        start.startsOn,
        _shiftDays(shifts, calendar, start.year, start.month),
      ),
    ),
];

/// The month starts the Hijri date is counted from: the main calendar's and no
/// other's. Empty when there is no main calendar. [choices] is what
/// [resolveChoices] answers.
List<HijriMonthStart> mainStarts(
  List<OfferedCalendar> calendars,
  CalendarChoices choices,
) => [
  for (final calendar in calendars)
    if (calendar.id == choices.main) ...shiftedStarts(calendar, choices.shifts),
];

/// The events of the followed calendars, in date order. An event shows once on
/// each day, however many calendars put it there. [choices] is what
/// [resolveChoices] answers.
///
/// A shifted date is the printed one moved, never one counted again from the
/// Hijri day: a calendar that prints a night occasion a day early keeps doing
/// so.
List<ShownEvent> shownEvents(
  List<ListedEvent> events,
  List<OfferedCalendar> calendars,
  CalendarChoices choices,
) {
  final followed = [
    for (final calendar in calendars)
      if (choices.followed.contains(calendar.id)) calendar,
  ];
  final shown = [
    for (final event in events) ..._days(event, followed, choices.shifts),
  ];
  return shown..sort((a, b) {
    final byDate = a.date.compareTo(b.date);
    return byDate != 0 ? byDate : a.event.title.compareTo(b.event.title);
  });
}

Iterable<ShownEvent> _days(
  ListedEvent event,
  List<OfferedCalendar> followed,
  List<MonthShift> shifts,
) {
  final byDate = <DateTime, List<ShownSource>>{};
  final hijri = event.hijri;
  for (final calendar in followed) {
    final days = hijri == null
        ? 0
        : _shiftDays(shifts, calendar, hijri.year, hijri.month);
    for (final given in event.dates) {
      if (given.calendar != calendar.id) continue;
      byDate
          .putIfAbsent(_addDays(given.date, days), () => [])
          .add(ShownSource(calendar, given.date));
    }
  }
  return byDate.entries.map((e) => ShownEvent(event, e.key, e.value));
}
