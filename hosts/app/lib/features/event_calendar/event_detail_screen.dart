import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/theme/app_theme.dart';
import '../../core/widgets/content_width_cap.dart';
import '../../core/widgets/tab_bar_inset.dart';
import 'calendar_view_data.dart';
import 'day_entries.dart';
import 'event_calendar_models.dart';
import 'event_calendar_provider.dart';
import 'shown_events.dart';

/// One event, looked up by id so a shift or a refresh shows at once.
class EventDetailScreen extends ConsumerWidget {
  const EventDetailScreen({super.key, required this.eventId});

  final String eventId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final calendar = ref.watch(eventCalendarProvider).value;
    final saved = ref.watch(calendarChoicesProvider);
    final data = calendar == null ? null : CalendarSnapshot(calendar, saved);
    final shown = [
      for (final s in data?.shown ?? const <ShownEvent>[])
        if (s.event.id == eventId) s,
    ];

    return Scaffold(
      appBar: AppBar(title: const Text('Event')),
      body: ContentWidthCap(
        child: data == null || shown.isEmpty
            ? const Center(
                child: Text('This event is no longer in your calendar.'),
              )
            : SingleChildScrollView(
                key: const ValueKey('event_calendar_detail'),
                padding: withTabBarInset(
                  context,
                  const EdgeInsets.all(AppTheme.spacingLG),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: _lines(context, data, shown),
                ),
              ),
      ),
    );
  }

  List<Widget> _lines(
    BuildContext context,
    CalendarSnapshot data,
    List<ShownEvent> shown,
  ) {
    final event = shown.first.event;
    final look = lookOf(event);
    final textTheme = Theme.of(context).textTheme;
    final hijri = event.hijri ?? data.hijriOf(shown.first.date);
    final noHijri = data.noHijriReason(shown.first.date);
    return [
      Text(event.title, style: textTheme.headlineSmall),
      const SizedBox(height: AppTheme.spacingSM),
      Row(
        children: [
          Icon(look.icon, color: look.color),
          const SizedBox(width: AppTheme.spacingSM),
          Expanded(child: Text(look.label)),
        ],
      ),
      const SizedBox(height: AppTheme.spacingMD),
      for (final day in shown) ...[
        Text(
          'English date: ${longDate(day.date)} '
          '(${day.sources.map((s) => s.calendar.name).join(', ')})',
          style: textTheme.bodyLarge,
        ),
        for (final note in movedNotes(day)) Text(note),
      ],
      if (hijri != null)
        Text(
          'Hijri date: ${hijriText(hijri.year, hijri.month, hijri.day)}',
          style: textTheme.bodyLarge,
        )
      else if (noHijri != null)
        Text(noHijri),
      if (shown.any((s) => data.differsOn(s.date, event.hijri)))
        const Text(calendarsDiffer),
      if (event.kind == EventKind.occasion) ..._printed(textTheme, data, event),
    ];
  }

  List<Widget> _printed(
    TextTheme textTheme,
    CalendarSnapshot data,
    ListedEvent event,
  ) => [
    const SizedBox(height: AppTheme.spacingLG),
    Text('Printed calendars', style: textTheme.titleLarge),
    for (final calendar in data.calendar.calendars)
      if (calendar.kind == CalendarKind.printed) ...[
        const SizedBox(height: AppTheme.spacingSM),
        Text(calendar.name, style: textTheme.labelLarge),
        Text(_datesIn(event, calendar.id)),
      ],
  ];

  String _datesIn(ListedEvent event, String calendarId) {
    final dates = [
      for (final given in event.dates)
        if (given.calendar == calendarId) longDate(given.date),
    ];
    return dates.isEmpty ? 'No date for this event' : dates.join(', ');
  }
}
