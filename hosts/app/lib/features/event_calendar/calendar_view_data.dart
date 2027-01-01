import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../core/theme/app_theme.dart';
import '../meetings/models/meeting.dart';
import 'calendar_choices_store.dart';
import 'class_times.dart';
import 'event_calendar_models.dart';
import 'hijri_date.dart';
import 'shown_events.dart';

/// What the screens draw, worked out from the saved calendar and choices.

const _hijriMonths = [
  'Muharram',
  'Safar',
  "Rabi' al-Awwal",
  "Rabi' al-Thani",
  'Jumada al-Awwal',
  'Jumada al-Thani',
  'Rajab',
  "Sha'ban",
  'Ramadan',
  'Shawwal',
  "Dhu al-Qa'dah",
  'Dhu al-Hijjah',
];

String hijriMonthName(int month) => _hijriMonths[month - 1];

String hijriText(int year, int month, int day) =>
    '$day ${hijriMonthName(month)} $year';

String longDate(DateTime date) => DateFormat('d MMMM y').format(date);
String shortDate(DateTime date) => DateFormat('d MMM y').format(date);
String dayHeading(DateTime date) => DateFormat('EEEE d MMMM y').format(date);
String monthTitle(DateTime month) => DateFormat('MMMM y').format(month);

/// `2027-06-15`, for keys and map lookups.
String isoDate(DateTime date) => DateFormat('yyyy-MM-dd').format(date);

/// The plain date of a moment, as the calendar holds dates.
DateTime plainDay(DateTime moment) =>
    DateTime.utc(moment.year, moment.month, moment.day);

/// The first day of [day]'s week, a Sunday as in the month grid.
DateTime weekStart(DateTime day) =>
    DateTime.utc(day.year, day.month, day.day - day.weekday % 7);

/// "13 to 19 Jun 2027", naming the first day's month and year where they
/// differ.
String weekTitle(DateTime start) {
  final end = DateTime.utc(start.year, start.month, start.day + 6);
  final from = start.year != end.year
      ? shortDate(start)
      : DateFormat(start.month != end.month ? 'd MMM' : 'd').format(start);
  return '$from to ${shortDate(end)}';
}

bool sameMonth(DateTime a, DateTime b) =>
    a.year == b.year && a.month == b.month;

/// How a kind of entry is drawn and named. Green and black are kept for
/// celebration and mourning.
typedef EntryLook = ({String label, IconData icon, Color color});

const EntryLook classLook = (
  label: 'Class',
  icon: Icons.school_outlined,
  color: AppTheme.mediumText,
);

const EntryLook meetingLook = (
  label: 'Meeting',
  icon: Icons.groups_outlined,
  color: AppTheme.mediumText,
);

const EntryLook cancelledMeetingLook = (
  label: 'Meeting, cancelled',
  icon: Icons.groups_outlined,
  color: AppTheme.mediumText,
);

EntryLook meetingLookOf(MeetingSummary meeting) =>
    meeting.cancelled ? cancelledMeetingLook : meetingLook;

/// [style], struck through for what is cancelled.
TextStyle? titleStyle(EntryLook look, TextStyle? style) =>
    look == cancelledMeetingLook
    ? style?.copyWith(decoration: TextDecoration.lineThrough)
    : style;

EntryLook lookOf(ListedEvent event) => switch ((event.kind, event.mark)) {
  (EventKind.occasion, EventMark.celebration) => (
    label: 'Occasion, celebration',
    icon: Icons.star,
    color: AppTheme.celebrationGreen,
  ),
  (EventKind.occasion, EventMark.mourning) => (
    label: 'Occasion, mourning',
    icon: Icons.flag,
    color: AppTheme.mourningBlack,
  ),
  (EventKind.occasion, null) => (
    label: 'Occasion',
    icon: Icons.mosque_outlined,
    color: AppTheme.mediumText,
  ),
  (EventKind.quiz, _) => (
    label: 'Quiz',
    icon: Icons.quiz_outlined,
    color: AppTheme.mediumText,
  ),
  (EventKind.event, _) => (
    label: 'Event',
    icon: Icons.event_outlined,
    color: AppTheme.mediumText,
  ),
};

/// The calendar as this member sees it.
class CalendarSnapshot {
  CalendarSnapshot(this.calendar, CalendarChoices? saved)
    : choices = resolveChoices(calendar.calendars, saved);

  final EventCalendar calendar;
  final CalendarChoices choices;

  late final List<ShownEvent> shown = shownEvents(
    calendar.events,
    calendar.calendars,
    choices,
  );
  late final List<HijriMonthStart> starts = mainStarts(
    calendar.calendars,
    choices,
  );

  late final Map<DateTime, List<ShownEvent>> byDay = _byDay();

  Map<DateTime, List<ShownEvent>> _byDay() {
    final days = <DateTime, List<ShownEvent>>{};
    for (final event in shown) {
      days.putIfAbsent(event.date, () => []).add(event);
    }
    return days;
  }

  OfferedCalendar? get main =>
      calendar.calendars.where((c) => c.id == choices.main).firstOrNull;

  List<OfferedCalendar> get followed => [
    for (final c in calendar.calendars)
      if (choices.followed.contains(c.id)) c,
  ];

  List<OfferedCalendar> get followedPrinted => [
    for (final c in followed)
      if (c.kind == CalendarKind.printed) c,
  ];

  HijriDate? hijriOf(DateTime day) => hijriDateOf(day, starts);

  bool differsOn(DateTime day, HijriDate? own) =>
      hijriDiffers(day, own, starts);

  /// Why [day] has no Hijri date; null when there is nothing to say.
  String? noHijriReason(DateTime day) {
    if (calendar.calendars.isEmpty) return null;
    final from = main;
    if (from == null) return 'Follow a printed calendar to see the Hijri date';
    // A day the calendar as printed does date was lost to the member's shift,
    // and it is that date's month they moved.
    final printed = hijriDateOf(day, from.monthStarts);
    return printed == null || hijriOf(day) != null
        ? '${from.name} gives no Hijri date for this day'
        : 'You moved ${hijriMonthName(printed.month)} ${printed.year} in '
              '${from.name}, so this day has no Hijri date';
  }

  /// The followed printed calendars with no date in [month].
  List<OfferedCalendar> withoutDatesIn(DateTime month) => [
    for (final c in followedPrinted)
      if (!shown.any(
        (e) =>
            sameMonth(e.date, month) &&
            e.sources.any((s) => s.calendar.id == c.id),
      ))
        c,
  ];

  /// The printed calendars to offer for [month]: those not followed that have
  /// a date in it, when no followed printed calendar has.
  List<OfferedCalendar> offersFor(DateTime month) {
    final printed = followedPrinted;
    if (printed.isEmpty || withoutDatesIn(month).length < printed.length) {
      return const [];
    }
    return [
      for (final c in calendar.calendars)
        if (c.kind == CalendarKind.printed &&
            !choices.followed.contains(c.id) &&
            calendar.events.any(
              (e) => e.dates.any(
                (d) => d.calendar == c.id && sameMonth(d.date, month),
              ),
            ))
          c,
    ];
  }

  /// The member's shifts that move something in [month].
  List<MonthShift> shiftsIn(DateTime month) => [
    for (final shift in choices.shifts)
      if (_touches(shift, month)) shift,
  ];

  bool _touches(MonthShift shift, DateTime month) {
    final calendar = followedPrinted
        .where((c) => c.id == shift.calendar)
        .firstOrNull;
    if (calendar == null) return false;
    final starts = shiftedStarts(calendar, choices.shifts);
    final start = starts
        .where((s) => s.year == shift.year && s.month == shift.month)
        .firstOrNull;
    if (start != null &&
        (sameMonth(start.startsOn, month) ||
            sameMonth(_lastDayOf(start, starts), month))) {
      return true;
    }
    // Also where the calendar prints the start, which the shift may have carried
    // into the neighbouring English month.
    if (calendar.monthStarts.any(
      (s) =>
          s.year == shift.year &&
          s.month == shift.month &&
          sameMonth(s.startsOn, month),
    )) {
      return true;
    }
    return shown.any(
      (e) =>
          e.event.hijri?.year == shift.year &&
          e.event.hijri?.month == shift.month &&
          e.sources.any(
            (s) =>
                s.calendar.id == shift.calendar &&
                (sameMonth(e.date, month) || sameMonth(s.printed, month)),
          ),
    );
  }
}

/// The day before the next Hijri month starts, or the 30th day while that
/// start is unknown.
DateTime _lastDayOf(HijriMonthStart month, List<HijriMonthStart> starts) {
  final year = month.month == 12 ? month.year + 1 : month.year;
  final number = month.month == 12 ? 1 : month.month + 1;
  final next = starts
      .where((s) => s.year == year && s.month == number)
      .firstOrNull;
  final from = next?.startsOn ?? month.startsOn;
  final days = next == null ? 29 : -1;
  return DateTime.utc(from.year, from.month, from.day + days);
}

/// The Hijri months of [calendar] a member can adjust: those with a month
/// start or an occasion that have not ended by [today], and any already
/// shifted. In order.
List<(int, int)> monthsToAdjust(
  OfferedCalendar calendar,
  List<ListedEvent> events,
  List<MonthShift> shifts,
  DateTime today,
) {
  final starts = shiftedStarts(calendar, shifts);
  final months = <(int, int)>{
    for (final start in starts)
      if (!_lastDayOf(start, starts).isBefore(today)) (start.year, start.month),
    for (final event in events)
      if (event.hijri case final hijri?)
        if (event.dates.any(
          (d) => d.calendar == calendar.id && !d.date.isBefore(today),
        ))
          (hijri.year, hijri.month),
    for (final shift in shifts)
      if (shift.calendar == calendar.id) (shift.year, shift.month),
  };
  return months.toList()..sort(
    (a, b) => a.$1 != b.$1 ? a.$1.compareTo(b.$1) : a.$2.compareTo(b.$2),
  );
}

/// The first and last date [calendarId] gives for any event.
(DateTime, DateTime)? coveredPeriod(
  List<ListedEvent> events,
  String calendarId,
) {
  final dates = [
    for (final event in events)
      for (final given in event.dates)
        if (given.calendar == calendarId) given.date,
  ]..sort();
  return dates.isEmpty ? null : (dates.first, dates.last);
}

/// Meetings by the day they fall on, in the phone's time, earliest first.
Map<DateTime, List<MeetingSummary>> meetingsByDay(
  Iterable<MeetingSummary> meetings,
) {
  final byDay = <DateTime, List<MeetingSummary>>{};
  final sorted = [...meetings]
    ..sort((a, b) => a.startsAt.compareTo(b.startsAt));
  for (final meeting in sorted) {
    final day = plainDay(phoneTime(meeting.startsAt));
    byDay.putIfAbsent(day, () => []).add(meeting);
  }
  return byDay;
}

/// Class times by the day they fall on, in the phone's time.
Map<DateTime, List<ClassTime>> classTimesByDay(
  List<ShownClass> classes,
  DateTime from,
  DateTime to,
) {
  final byDay = <DateTime, List<ClassTime>>{};
  for (final time in classTimesBetween(classes, from, to, phoneTime)) {
    byDay.putIfAbsent(plainDay(time.at), () => []).add(time);
  }
  return byDay;
}
