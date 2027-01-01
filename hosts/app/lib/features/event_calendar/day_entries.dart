import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../core/theme/app_theme.dart';
import '../../core/widgets/app_surface_card.dart';
import '../meetings/models/meeting.dart';
import 'calendar_view_data.dart';
import 'class_times.dart';
import 'hour_grid.dart';
import 'shown_events.dart';

const calendarsDiffer = 'Calendars can differ by a day';

/// "Printed 15 Jun, moved by you" for each calendar whose printed date the
/// member's shift moved.
List<String> movedNotes(ShownEvent shown) => [
  for (final source in shown.sources)
    if (source.printed != shown.date)
      shown.sources.length == 1
          ? 'Printed ${DateFormat('d MMM').format(source.printed)}, '
                'moved by you'
          : '${source.calendar.name}: printed '
                '${DateFormat('d MMM').format(source.printed)}, moved by you',
];

/// Whose date it is, the occasion's own Hijri date, and why either may differ
/// from the day's.
List<String> entryNotes(CalendarSnapshot data, ShownEvent shown) {
  final own = shown.event.hijri;
  return [
    shown.sources.map((s) => s.calendar.name).join(', '),
    if (own != null) hijriText(own.year, own.month, own.day),
    if (data.differsOn(shown.date, own)) calendarsDiffer,
    ...movedNotes(shown),
  ];
}

/// One day's Hijri date (or why there is none), events and class times: as
/// text, or with the class times on an [HourGrid].
class DayEntries extends StatelessWidget {
  const DayEntries({
    super.key,
    required this.data,
    required this.day,
    required this.events,
    required this.classes,
    required this.onEventTap,
    required this.onClassTap,
    required this.meetings,
    required this.onMeetingTap,
    this.onDayTap,
    this.selected,
    this.clock,
  });

  final CalendarSnapshot data;
  final DateTime day;
  final List<ShownEvent> events;
  final List<ClassTime> classes;
  final void Function(ShownEvent shown) onEventTap;
  final void Function(int classId) onClassTap;
  final List<MeetingSummary> meetings;
  final void Function(int id) onMeetingTap;

  /// Makes the heading a button.
  final VoidCallback? onDayTap;

  /// Said to a screen reader where one of several days is selected.
  final bool? selected;

  /// Given, the class times are drawn hour by hour, with the present time.
  final DateTime Function()? clock;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    final hijri = data.hijriOf(day);
    final hijriLine = hijri == null
        ? data.noHijriReason(day)
        : hijriText(hijri.year, hijri.month, hijri.day);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Semantics(
          header: true,
          button: onDayTap != null,
          selected: selected,
          child: InkWell(
            onTap: onDayTap,
            child: Container(
              constraints: BoxConstraints(
                minHeight: onDayTap == null ? 0 : kMinInteractiveDimension,
              ),
              alignment: AlignmentDirectional.centerStart,
              child: Text(dayHeading(day), style: textTheme.titleLarge),
            ),
          ),
        ),
        if (hijriLine != null) Text(hijriLine, style: textTheme.bodyMedium),
        const SizedBox(height: AppTheme.spacingSM),
        if (events.isEmpty && classes.isEmpty && meetings.isEmpty)
          const Text('Nothing on this day'),
        for (final shown in events)
          _Entry(
            key: ValueKey(
              'event_calendar_event_${shown.event.id}_${isoDate(shown.date)}',
            ),
            look: lookOf(shown.event),
            title: shown.event.title,
            details: entryNotes(data, shown),
            onTap: () => onEventTap(shown),
          ),
        if (clock case final clock?)
          // Another day is another grid, which opens at its own place.
          KeyedSubtree(
            key: ValueKey(day),
            child: HourGrid(
              key: const ValueKey('event_calendar_hours'),
              day: day,
              clock: clock,
              entries: [
                for (final time in classes) _timed(time),
                for (final meeting in meetings) _timedMeeting(meeting),
              ],
            ),
          )
        else ...[
          for (final time in classes)
            _Entry(
              key: _classKey(time),
              look: classLook,
              title: time.code,
              details: [DateFormat('h:mm a').format(time.at)],
              onTap: () => onClassTap(time.classId),
            ),
          for (final meeting in meetings)
            _Entry(
              key: _meetingKey(meeting),
              look: meetingLookOf(meeting),
              title: meeting.name,
              details: [
                DateFormat('h:mm a').format(phoneTime(meeting.startsAt)),
              ],
              onTap: () => onMeetingTap(meeting.id),
            ),
        ],
      ],
    );
  }

  Key _classKey(ClassTime time) => ValueKey(
    'event_calendar_class_${time.classId}_${isoDate(day)}_'
    '${DateFormat('HHmm').format(time.at)}',
  );

  Key _meetingKey(MeetingSummary meeting) =>
      ValueKey('event_calendar_meeting_${meeting.id}');

  TimedEntry _timedMeeting(MeetingSummary meeting) => (
    key: _meetingKey(meeting),
    start: phoneTime(meeting.startsAt),
    length: meeting.length,
    title: meeting.name,
    look: meetingLookOf(meeting),
    onTap: () => onMeetingTap(meeting.id),
  );

  /// A class has no known end, so it is drawn as one hour.
  TimedEntry _timed(ClassTime time) => (
    key: _classKey(time),
    start: time.at,
    length: const Duration(hours: 1),
    title: time.code,
    look: classLook,
    onTap: () => onClassTap(time.classId),
  );
}

class _Entry extends StatelessWidget {
  const _Entry({
    super.key,
    required this.look,
    required this.title,
    required this.details,
    required this.onTap,
  });

  final EntryLook look;
  final String title;
  final List<String> details;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTheme.spacingSM),
      child: AppSurfaceCard(
        onTap: onTap,
        padding: const EdgeInsets.all(AppTheme.spacingMD),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Icon(look.icon, color: look.color),
            const SizedBox(width: AppTheme.spacingMD),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    look.label,
                    style: textTheme.labelMedium?.copyWith(color: look.color),
                  ),
                  Text(title, style: titleStyle(look, textTheme.titleLarge)),
                  for (final line in details)
                    Text(line, style: textTheme.bodySmall),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
