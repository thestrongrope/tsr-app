import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../core/router/route_config.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/app_error_view.dart';
import '../../core/widgets/app_snackbar.dart';
import '../../core/widgets/content_width_cap.dart';
import '../../core/widgets/refreshable_content.dart';
import '../../core/widgets/sign_in_invite.dart';
import '../../core/widgets/tab_bar_inset.dart';
import '../meetings/models/meeting.dart';
import '../meetings/providers/meetings_provider.dart';
import '../meetings/screens/meeting_screen.dart';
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

enum CalendarView {
  month('Month'),
  week('Week'),
  day('Day'),
  agenda('Agenda');

  const CalendarView(this.label);
  final String label;
}

/// The event calendar (issues 407 and 441): by month, week or day, and an
/// agenda of the month.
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
  CalendarView _view = CalendarView.month;
  final _page = ScrollController();

  @override
  void initState() {
    super.initState();
    // Not while the tree is being built: it may change the provider.
    Future.microtask(() {
      if (mounted) ref.read(eventCalendarProvider.notifier).opened();
    });
  }

  @override
  void dispose() {
    _page.dispose();
    super.dispose();
  }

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
    final (meetings, meetingsFailed) = _meetings(data, selected);
    return RefreshableContent(
      onRefresh: () {
        ref.invalidate(monthMeetingsProvider);
        return ref.read(eventCalendarProvider.notifier).refresh();
      },
      child: SingleChildScrollView(
        key: const ValueKey('event_calendar_screen_list'),
        controller: _page,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: withTabBarInset(
          context,
          const EdgeInsets.all(AppTheme.spacingLG),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            ..._about(data),
            _viewSwitch(today, selected),
            _header(today, selected, first, last),
            ..._notes(data, selected),
            if (meetingsFailed) const Text('Meetings could not be loaded.'),
            ..._days(data, meetings, today, selected, first, last),
          ],
        ),
      ),
    );
  }

  /// The saved meetings and, for a month they do not cover, that month's; and
  /// whether asking for those failed.
  (Map<DateTime, List<MeetingSummary>>, bool) _meetings(
    CalendarSnapshot data,
    DateTime selected,
  ) {
    final byId = {for (final m in data.calendar.meetings) m.id: m};
    final (from, to) = meetingDays(data.calendar.fetchedAt);
    // The grid also shows a few days of the months either side. A day is kept
    // in hand at each end: the window is of UTC days.
    final covered =
        DateTime.utc(selected.year, selected.month, -6).isAfter(from) &&
        DateTime.utc(selected.year, selected.month + 1, 7).isBefore(to);
    if (covered) return (meetingsByDay(byId.values), false);
    final asked = ref.watch(
      monthMeetingsProvider(DateTime.utc(selected.year, selected.month)),
    );
    for (final m in asked.value ?? const <MeetingSummary>[]) {
      byId[m.id] = m;
    }
    return (meetingsByDay(byId.values), asked.hasError);
  }

  /// The chosen view's days; the grid has the selected day under it.
  List<Widget> _days(
    CalendarSnapshot data,
    Map<DateTime, List<MeetingSummary>> meetings,
    DateTime today,
    DateTime selected,
    DateTime first,
    DateTime last,
  ) {
    final events = data.byDay;
    // The grid and a week also show a few days of the months either side.
    final classes = classTimesByDay(
      data.calendar.classes,
      DateTime.utc(selected.year, selected.month, -6),
      DateTime.utc(selected.year, selected.month + 1, 7),
    );
    Widget day(
      DateTime date, {
      VoidCallback? onDayTap,
      bool? selected,
      DateTime Function()? clock,
    }) => DayEntries(
      data: data,
      day: date,
      events: events[date] ?? const [],
      classes: classes[date] ?? const [],
      meetings: meetings[date] ?? const [],
      onMeetingTap: _openMeeting,
      onEventTap: _openEvent,
      onClassTap: _openClass,
      onDayTap: onDayTap,
      selected: selected,
      clock: clock,
    );
    Widget panel(Widget child) => KeyedSubtree(
      key: const ValueKey('event_calendar_day_panel'),
      child: child,
    );
    return switch (_view) {
      CalendarView.agenda => [
        _agendaList(
          selected,
          events,
          classes,
          meetings,
          (date) => day(date, onDayTap: () => _openDay(date)),
        ),
      ],
      CalendarView.day => [
        panel(day(selected, clock: ref.watch(eventCalendarClockProvider))),
      ],
      CalendarView.week => [
        for (final date in _weekOf(selected))
          Container(
            key: ValueKey('event_calendar_week_${isoDate(date)}'),
            padding: const EdgeInsets.all(AppTheme.spacingSM),
            decoration: BoxDecoration(
              color: date == selected ? AppTheme.selectedDay : null,
              border: date == selected
                  ? Border.all(color: AppTheme.mediumText, width: 2)
                  : null,
              borderRadius: BorderRadius.circular(AppTheme.radiusSM),
            ),
            child: day(
              date,
              onDayTap: date.isBefore(first) || date.isAfter(last)
                  ? null
                  : () => _openDay(date),
              selected: date == selected,
            ),
          ),
      ],
      CalendarView.month => [
        MonthGrid(
          data: data,
          selected: selected,
          today: today,
          firstDay: first,
          lastDay: last,
          events: events,
          classes: classes,
          meetings: meetings,
          onSelected: _select,
        ),
        const SizedBox(height: AppTheme.spacingLG),
        panel(day(selected, onDayTap: () => _openDay(selected))),
      ],
    };
  }

  void _select(DateTime date) => setState(() => _selected = date);

  /// A day's heading opens it hour by hour, from the top of the page.
  void _openDay(DateTime date) {
    setState(() {
      _selected = date;
      _view = CalendarView.day;
    });
    _page.jumpTo(0);
  }

  List<DateTime> _weekOf(DateTime day) {
    final start = weekStart(day);
    return [
      for (var i = 0; i < 7; i++)
        DateTime.utc(start.year, start.month, start.day + i),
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

  Widget _viewSwitch(DateTime today, DateTime selected) => Wrap(
    spacing: AppTheme.spacingSM,
    children: [
      for (final view in CalendarView.values)
        ChoiceChip(
          key: ValueKey('event_calendar_view_${view.name}'),
          label: Text(view.label),
          selected: _view == view,
          onSelected: (_) => setState(() => _view = view),
        ),
      if (selected != today)
        TextButton(
          key: const ValueKey('event_calendar_today'),
          onPressed: () => _select(today),
          child: const Text('Today'),
        ),
    ],
  );

  Widget _header(
    DateTime today,
    DateTime selected,
    DateTime first,
    DateTime last,
  ) {
    final (unit, days) = switch (_view) {
      CalendarView.week => ('week', 7),
      CalendarView.day => ('day', 1),
      CalendarView.month || CalendarView.agenda => ('month', 0),
    };
    VoidCallback? step(int months) {
      if (days > 0) return _stepDays(selected, months * days, first, last);
      final target = DateTime.utc(selected.year, selected.month + months);
      if (target.isBefore(DateTime.utc(first.year, first.month)) ||
          target.isAfter(last)) {
        return null;
      }
      return () => _select(sameMonth(target, today) ? today : target);
    }

    return Row(
      children: [
        IconButton(
          key: const ValueKey('event_calendar_previous_month'),
          tooltip: 'Previous $unit',
          icon: const Icon(Icons.chevron_left),
          onPressed: step(-1),
        ),
        Expanded(
          child: Semantics(
            header: true,
            child: Text(
              _view == CalendarView.week
                  ? weekTitle(weekStart(selected))
                  : monthTitle(selected),
              key: const ValueKey('event_calendar_month_title'),
              textAlign: TextAlign.center,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
          ),
        ),
        IconButton(
          key: const ValueKey('event_calendar_next_month'),
          tooltip: 'Next $unit',
          icon: const Icon(Icons.chevron_right),
          onPressed: step(1),
        ),
      ],
    );
  }

  /// [days] on from [selected], stopping at the calendar's first and last day;
  /// null when it is already there.
  VoidCallback? _stepDays(
    DateTime selected,
    int days,
    DateTime first,
    DateTime last,
  ) {
    var target = DateTime.utc(
      selected.year,
      selected.month,
      selected.day + days,
    );
    if (target.isBefore(first)) target = first;
    if (target.isAfter(last)) target = last;
    return target == selected ? null : () => _select(target);
  }

  /// For each month on screen: the months the member moved, the calendars with
  /// nothing in it, and those to follow instead.
  List<Widget> _notes(CalendarSnapshot data, DateTime selected) {
    final week = _weekOf(selected);
    final months = [
      if (_view != CalendarView.week) selected else week.first,
      if (_view == CalendarView.week && !sameMonth(week.first, week.last))
        week.last,
    ];
    final shifts = {for (final month in months) ...data.shiftsIn(month)};
    return [
      for (final shift in shifts) _moved(data, shift),
      for (final month in months) ...[
        for (final calendar in data.withoutDatesIn(month))
          Text('${calendar.name} has no dates for ${monthTitle(month)}'),
        for (final calendar in data.offersFor(month))
          _offer(data, calendar, month),
      ],
      const SizedBox(height: AppTheme.spacingSM),
    ];
  }

  Widget _offer(
    CalendarSnapshot data,
    OfferedCalendar calendar,
    DateTime month,
  ) => Wrap(
    crossAxisAlignment: WrapCrossAlignment.center,
    children: [
      Text('${calendar.name} has dates for ${monthTitle(month)}'),
      TextButton(
        key: ValueKey(
          'event_calendar_follow_${calendar.id}_${month.year}_${month.month}',
        ),
        onPressed: () => _saveChoice(
          (choices) =>
              choices.follow(data.calendar.calendars, calendar.id, on: true),
        ),
        child: const Text('Follow'),
      ),
    ],
  );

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
          onPressed: () => _saveChoice(
            (choices) => choices.shiftMonth(
              data.calendar.calendars,
              MonthShift(shift.calendar, shift.year, shift.month, 0),
            ),
          ),
          child: const Text('Undo'),
        ),
      ],
    );
  }

  Future<void> _saveChoice(
    Future<void> Function(CalendarChoicesNotifier choices) change,
  ) async {
    try {
      await change(ref.read(calendarChoicesProvider.notifier));
    } catch (e) {
      debugPrint('🟡 Failed to save a calendar choice: $e');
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
    Map<DateTime, List<MeetingSummary>> meetings,
    Widget Function(DateTime date) day,
  ) {
    final days = {
      ...events.keys,
      ...classes.keys,
      ...meetings.keys,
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

  void _openMeeting(int id) {
    Navigator.of(
      context,
    ).push(MaterialPageRoute<void>(builder: (_) => MeetingScreen(id: id)));
  }

  /// The class page is inside the tabs and the calendar is not, so `go`; see
  /// [AppRoutes.isOutsideTabs].
  void _openClass(int classId) => context.go(
    AppRoutes.classDashboardDetail.replaceFirst(':classId', '$classId'),
  );

  void _openEvent(ShownEvent shown) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => EventDetailScreen(eventId: shown.event.id),
      ),
    );
  }
}
