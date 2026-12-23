import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../core/theme/app_theme.dart';
import '../../core/widgets/app_error_view.dart';
import '../../core/widgets/app_snackbar.dart';
import '../../core/widgets/content_width_cap.dart';
import '../../core/widgets/refreshable_content.dart';
import '../../core/widgets/sign_in_invite.dart';
import 'calendar_choices_store.dart';
import 'calendar_view_data.dart';
import 'class_times.dart';
import 'day_entries.dart';
import 'event_calendar_models.dart';
import 'event_calendar_provider.dart';
import 'event_detail_screen.dart';
import 'month_grid.dart';
import 'my_calendars_sheet.dart';
import 'shown_events.dart';

const _signInMessage = 'See your calendar';

/// The event calendar (issue 407): a month view and an agenda by day.
class EventCalendarScreen extends StatelessWidget {
  const EventCalendarScreen({super.key});

  @override
  Widget build(BuildContext context) => const SignedInOnly(
    title: 'Calendar',
    message: _signInMessage,
    child: _Calendar(),
  );
}

class _Calendar extends ConsumerStatefulWidget {
  const _Calendar();

  @override
  ConsumerState<_Calendar> createState() => _CalendarState();
}

class _CalendarState extends ConsumerState<_Calendar> {
  /// The month on screen is the selected day's.
  DateTime? _selected;
  bool _agenda = false;

  @override
  Widget build(BuildContext context) {
    final calendar = ref.watch(eventCalendarProvider);
    final saved = ref.watch(calendarChoicesProvider);
    final offered = calendar.value?.calendars ?? const <OfferedCalendar>[];

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: const Text('Calendar'),
        actions: [
          if (offered.isNotEmpty)
            IconButton(
              key: const ValueKey('event_calendar_my_calendars'),
              tooltip: 'My calendars',
              icon: const Icon(Icons.tune),
              onPressed: () => showMyCalendarsSheet(context),
            ),
        ],
      ),
      body: ContentWidthCap(
        child: calendar.when(
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (error, _) => AppErrorView(
            error: error,
            onRetry: ref.read(eventCalendarProvider.notifier).refresh,
          ),
          // Null for a signed-in account with no member behind it.
          data: (value) => value == null
              ? const Center(child: SignInInvite(message: _signInMessage))
              : _body(CalendarSnapshot(value, saved)),
        ),
      ),
    );
  }

  Widget _body(CalendarSnapshot data) {
    final today = plainDay(ref.watch(eventCalendarClockProvider)());
    final (first, last) = _bounds(data, today);
    var selected = _selected ?? today;
    if (selected.isBefore(first)) selected = first;
    if (selected.isAfter(last)) selected = last;
    return RefreshableContent(
      onRefresh: ref.read(eventCalendarProvider.notifier).refresh,
      child: SingleChildScrollView(
        key: const ValueKey('event_calendar_screen_list'),
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppTheme.spacingLG),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            ..._about(data),
            _viewSwitch(),
            _monthHeader(today, selected, first, last),
            ..._monthNotes(data, selected),
            ..._days(data, today, selected, first, last),
          ],
        ),
      ),
    );
  }

  /// The agenda, or the grid with the selected day under it.
  List<Widget> _days(
    CalendarSnapshot data,
    DateTime today,
    DateTime selected,
    DateTime first,
    DateTime last,
  ) {
    final events = <DateTime, List<ShownEvent>>{};
    for (final shown in data.shown) {
      events.putIfAbsent(shown.date, () => []).add(shown);
    }
    // The grid also shows a few days of the months either side.
    final classes = classTimesByDay(
      data.calendar.classes,
      DateTime.utc(selected.year, selected.month, -6),
      DateTime.utc(selected.year, selected.month + 1, 7),
    );
    Widget day(DateTime date) => DayEntries(
      data: data,
      day: date,
      events: events[date] ?? const [],
      classes: classes[date] ?? const [],
      onEventTap: _openEvent,
    );
    if (_agenda) return [_agendaList(selected, events, classes, day)];
    return [
      MonthGrid(
        data: data,
        selected: selected,
        today: today,
        firstDay: first,
        lastDay: last,
        events: events,
        classes: classes,
        onSelected: (date) => setState(() => _selected = date),
      ),
      const SizedBox(height: AppTheme.spacingLG),
      KeyedSubtree(
        key: const ValueKey('event_calendar_day_panel'),
        child: day(selected),
      ),
    ];
  }

  /// A year back and two ahead, and further where an event is.
  (DateTime, DateTime) _bounds(CalendarSnapshot data, DateTime today) {
    var first = DateTime.utc(today.year - 1);
    var last = DateTime.utc(today.year + 2, 12, 31);
    for (final shown in data.shown) {
      if (shown.date.isBefore(first)) first = shown.date;
      if (shown.date.isAfter(last)) last = shown.date;
    }
    return (first, last);
  }

  List<Widget> _about(CalendarSnapshot data) {
    final fetched = data.calendar.fetchedAt.toLocal();
    final main = data.main;
    return [
      Text(
        'Last updated ${DateFormat('d MMM y, h:mm a').format(fetched)}',
        style: Theme.of(context).textTheme.bodySmall,
      ),
      if (data.calendar.calendars.isEmpty)
        const Text('TSR has not published the calendar yet.')
      else ...[
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: TextButton.icon(
            key: const ValueKey('event_calendar_main_calendar'),
            onPressed: () => showMyCalendarsSheet(context),
            icon: const Icon(Icons.tune),
            label: Text(
              main == null
                  ? 'No printed calendar followed'
                  : 'Hijri date: ${main.name}',
            ),
          ),
        ),
        Text(
          'The Islamic day begins at the sunset before.',
          style: Theme.of(context).textTheme.bodySmall,
        ),
      ],
      const SizedBox(height: AppTheme.spacingSM),
    ];
  }

  Widget _viewSwitch() => Wrap(
    spacing: AppTheme.spacingSM,
    children: [
      for (final (agenda, name, label) in const [
        (false, 'month', 'Month'),
        (true, 'agenda', 'Agenda'),
      ])
        ChoiceChip(
          key: ValueKey('event_calendar_view_$name'),
          label: Text(label),
          selected: _agenda == agenda,
          onSelected: (_) => setState(() => _agenda = agenda),
        ),
    ],
  );

  Widget _monthHeader(
    DateTime today,
    DateTime selected,
    DateTime first,
    DateTime last,
  ) {
    VoidCallback? step(int months) {
      final target = DateTime.utc(selected.year, selected.month + months);
      if (target.isBefore(DateTime.utc(first.year, first.month)) ||
          target.isAfter(last)) {
        return null;
      }
      return () =>
          setState(() => _selected = sameMonth(target, today) ? today : target);
    }

    return Row(
      children: [
        IconButton(
          key: const ValueKey('event_calendar_previous_month'),
          tooltip: 'Previous month',
          icon: const Icon(Icons.chevron_left),
          onPressed: step(-1),
        ),
        Expanded(
          child: Semantics(
            header: true,
            child: Text(
              monthTitle(selected),
              key: const ValueKey('event_calendar_month_title'),
              textAlign: TextAlign.center,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
          ),
        ),
        IconButton(
          key: const ValueKey('event_calendar_next_month'),
          tooltip: 'Next month',
          icon: const Icon(Icons.chevron_right),
          onPressed: step(1),
        ),
      ],
    );
  }

  /// The months the member moved, and the calendars with nothing this month.
  List<Widget> _monthNotes(CalendarSnapshot data, DateTime month) => [
    for (final shift in data.shiftsIn(month)) _moved(data, shift),
    for (final calendar in data.withoutDatesIn(month))
      Text('${calendar.name} has no dates for ${monthTitle(month)}'),
    const SizedBox(height: AppTheme.spacingSM),
  ];

  Widget _moved(CalendarSnapshot data, MonthShift shift) {
    final name = data.followed.firstWhere((c) => c.id == shift.calendar).name;
    return Wrap(
      crossAxisAlignment: WrapCrossAlignment.center,
      children: [
        Text(
          'Moved by you: ${hijriMonthName(shift.month)} ${shift.year}, $name, '
          'a day ${shift.days < 0 ? 'earlier' : 'later'}',
        ),
        TextButton(
          key: ValueKey(
            'event_calendar_undo_${shift.calendar}_${shift.year}_'
            '${shift.month}',
          ),
          onPressed: () => _undo(data, shift),
          child: const Text('Undo'),
        ),
      ],
    );
  }

  Future<void> _undo(CalendarSnapshot data, MonthShift shift) async {
    try {
      await ref
          .read(calendarChoicesProvider.notifier)
          .shiftMonth(
            data.calendar.calendars,
            MonthShift(shift.calendar, shift.year, shift.month, 0),
          );
    } catch (e) {
      debugPrint('🟡 Failed to undo a month shift: $e');
      if (!mounted) return;
      AppSnackBar.showError(
        context,
        message: 'Your choice could not be saved. Please try again.',
      );
    }
  }

  Widget _agendaList(
    DateTime month,
    Map<DateTime, List<ShownEvent>> events,
    Map<DateTime, List<ClassTime>> classes,
    Widget Function(DateTime date) day,
  ) {
    final days = {
      ...events.keys,
      ...classes.keys,
    }.where((date) => sameMonth(date, month)).toList()..sort();
    return Column(
      key: const ValueKey('event_calendar_agenda'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (days.isEmpty) const Text('Nothing this month'),
        for (final date in days) ...[
          day(date),
          const SizedBox(height: AppTheme.spacingMD),
        ],
      ],
    );
  }

  void _openEvent(ShownEvent shown) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => EventDetailScreen(eventId: shown.event.id),
      ),
    );
  }
}
