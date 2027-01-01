import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../../core/router/route_config.dart';
import '../../../../core/theme/app_theme.dart';
import '../../../../core/widgets/app_surface_card.dart';
import '../../../event_calendar/calendar_view_data.dart';
import '../../../event_calendar/class_times.dart';
import '../../../event_calendar/day_entries.dart';
import '../../../event_calendar/event_calendar_models.dart';
import '../../../event_calendar/event_calendar_provider.dart';
import '../../../event_calendar/shown_events.dart';
import '../../../meetings/screens/meeting_screen.dart';

/// Today in the member's own calendar, and the way into it (issue 441). Home
/// shows no calendar failure: without a saved copy the card is only the way in.
class TodayCard extends ConsumerStatefulWidget {
  const TodayCard({super.key});

  @override
  ConsumerState<TodayCard> createState() => _TodayCardState();
}

class _TodayCardState extends ConsumerState<TodayCard> {
  late final AppLifecycleListener _lifecycle;
  Timer? _midnight;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(onResume: _newDay);
    _waitForMidnight();
  }

  @override
  void dispose() {
    _midnight?.cancel();
    _lifecycle.dispose();
    super.dispose();
  }

  void _newDay() {
    setState(() {});
    _waitForMidnight();
  }

  void _waitForMidnight() {
    _midnight?.cancel();
    final now = ref.read(eventCalendarClockProvider)();
    final next = DateTime(now.year, now.month, now.day + 1);
    // A second over, so the clock has passed midnight when it is read.
    _midnight = Timer(
      next.difference(now) + const Duration(seconds: 1),
      _newDay,
    );
  }

  @override
  Widget build(BuildContext context) {
    final calendar = ref.watch(eventCalendarProvider).value;
    final saved = ref.watch(calendarChoicesProvider);
    final today = plainDay(ref.watch(eventCalendarClockProvider)());
    final textTheme = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(
        left: AppTheme.screenPadding,
        right: AppTheme.screenPadding,
        top: AppTheme.spacingMD,
      ),
      child: AppSurfaceCard(
        onTap: () => context.push(AppRoutes.eventCalendar),
        padding: const EdgeInsets.all(AppTheme.spacingMD),
        child: Row(
          children: [
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(dayHeading(today), style: textTheme.titleMedium),
                  if (calendar == null)
                    const Text('Open the calendar')
                  else
                    ..._summary(CalendarSnapshot(calendar, saved), today),
                ],
              ),
            ),
            const Icon(Icons.chevron_right),
          ],
        ),
      ),
    );
  }

  List<Widget> _summary(CalendarSnapshot data, DateTime today) {
    final hijri = data.hijriOf(today);
    final events = data.byDay[today] ?? const <ShownEvent>[];
    final classes =
        classTimesByDay(data.calendar.classes, today, today)[today] ?? const [];
    final meetings = meetingsByDay(data.calendar.meetings)[today] ?? const [];
    final empty = events.isEmpty && classes.isEmpty && meetings.isEmpty;
    final updated = plainDay(data.calendar.fetchedAt.toLocal());
    final published = data.calendar.calendars.isNotEmpty;
    final next = empty
        ? data.shown
              .where(
                (s) =>
                    s.event.kind == EventKind.occasion && s.date.isAfter(today),
              )
              .firstOrNull
        : null;
    return [
      if (hijri != null)
        Text(
          '${hijriText(hijri.year, hijri.month, hijri.day)} '
          '(${data.main!.name})',
        ),
      for (final shown in events)
        _TodayRow(
          look: lookOf(shown.event),
          title: shown.event.title,
          notes: entryNotes(data, shown),
        ),
      for (final time in classes)
        _TodayRow(
          look: classLook,
          title: '${time.code}, ${DateFormat('h:mm a').format(time.at)}',
        ),
      for (final meeting in meetings)
        InkWell(
          onTap: () => Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) => MeetingScreen(id: meeting.id),
            ),
          ),
          child: _TodayRow(
            look: meetingLookOf(meeting),
            title:
                '${meeting.name}, '
                '${DateFormat('h:mm a').format(phoneTime(meeting.startsAt))}',
          ),
        ),
      if (!published)
        const Text('Open the calendar')
      else if (empty)
        const Text('Nothing today'),
      if (next != null) ...[
        const SizedBox(height: AppTheme.spacingSM),
        Text('Next: ${shortDate(next.date)}'),
        _TodayRow(look: lookOf(next.event), title: next.event.title),
      ],
      if (updated != today)
        Text(
          'Last updated ${shortDate(updated)}',
          style: Theme.of(context).textTheme.bodySmall,
        ),
    ];
  }
}

class _TodayRow extends StatelessWidget {
  const _TodayRow({
    required this.look,
    required this.title,
    this.notes = const [],
  });

  final EntryLook look;
  final String title;
  final List<String> notes;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Padding(
      padding: const EdgeInsets.only(top: AppTheme.spacingSM),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(look.icon, color: look.color),
          const SizedBox(width: AppTheme.spacingSM),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  look.label,
                  style: textTheme.labelMedium?.copyWith(color: look.color),
                ),
                Text(title, style: titleStyle(look, textTheme.bodyLarge)),
                for (final note in notes)
                  Text(note, style: textTheme.bodySmall),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
