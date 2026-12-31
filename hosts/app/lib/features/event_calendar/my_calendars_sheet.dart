import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/theme/app_theme.dart';
import '../../core/widgets/tab_bar_inset.dart';
import 'calendar_choices_store.dart';
import 'calendar_view_data.dart';
import 'event_calendar_models.dart';
import 'event_calendar_provider.dart';
import 'shown_events.dart';

const keptOnThisDevice =
    'Kept on this device only. Another device, a new phone or a reinstall '
    'starts from the default.';

Future<void> showMyCalendarsSheet(BuildContext context) =>
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => const MyCalendarsSheet(),
    );

/// Which calendars to follow, which one gives the Hijri date, and the
/// member's moon-sighting correction of a month. Each change is saved at once.
class MyCalendarsSheet extends ConsumerStatefulWidget {
  const MyCalendarsSheet({super.key});

  @override
  ConsumerState<MyCalendarsSheet> createState() => _MyCalendarsSheetState();
}

class _MyCalendarsSheetState extends ConsumerState<MyCalendarsSheet> {
  bool _failed = false;

  Future<void> _save(Future<void> Function() change) async {
    setState(() => _failed = false);
    try {
      await change();
    } catch (e) {
      debugPrint('🟡 Failed to save calendar choices: $e');
      if (mounted) setState(() => _failed = true);
    }
  }

  CalendarChoicesNotifier get _choices =>
      ref.read(calendarChoicesProvider.notifier);

  @override
  Widget build(BuildContext context) {
    final calendar = ref.watch(eventCalendarProvider).value;
    final saved = ref.watch(calendarChoicesProvider);
    if (calendar == null) return const SizedBox.shrink();
    final data = CalendarSnapshot(calendar, saved);
    final textTheme = Theme.of(context).textTheme;

    return SingleChildScrollView(
      key: const ValueKey('my_calendars_sheet'),
      padding: withTabBarInset(
        context,
        const EdgeInsets.all(AppTheme.spacingLG),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              Expanded(
                child: Text('My calendars', style: textTheme.headlineSmall),
              ),
              IconButton(
                key: const ValueKey('my_calendars_close'),
                tooltip: 'Close',
                icon: const Icon(Icons.close),
                onPressed: () => Navigator.of(context).pop(),
              ),
            ],
          ),
          Text(keptOnThisDevice, style: textTheme.bodyMedium),
          if (_failed)
            Semantics(
              liveRegion: true,
              child: const Text(
                'Your choice could not be saved. Please try again.',
                style: TextStyle(color: AppTheme.errorRed),
              ),
            ),
          for (final offered in calendar.calendars) _follow(data, offered),
          if (data.followedPrinted.length > 1) ..._main(textTheme, data),
          for (final offered in data.followedPrinted)
            ..._months(textTheme, data, offered),
        ],
      ),
    );
  }

  Widget _follow(CalendarSnapshot data, OfferedCalendar offered) {
    final on = data.choices.followed.contains(offered.id);
    final last = on && data.choices.followed.length == 1;
    final period = coveredPeriod(data.calendar.events, offered.id);
    return SwitchListTile(
      key: ValueKey('my_calendars_follow_${offered.id}'),
      contentPadding: EdgeInsets.zero,
      title: Text(offered.name),
      subtitle: Text(
        [
          period == null
              ? 'No dates yet'
              : '${shortDate(period.$1)} to ${shortDate(period.$2)}',
          if (last) 'One calendar must stay on',
        ].join('\n'),
      ),
      value: on,
      onChanged: last
          ? null
          : (value) => _save(
              () => _choices.follow(
                data.calendar.calendars,
                offered.id,
                on: value,
              ),
            ),
    );
  }

  List<Widget> _main(TextTheme textTheme, CalendarSnapshot data) => [
    const SizedBox(height: AppTheme.spacingLG),
    Text('Hijri date from', style: textTheme.titleLarge),
    RadioGroup<String>(
      groupValue: data.choices.main,
      onChanged: (id) {
        if (id == null) return;
        _save(() => _choices.makeMain(data.calendar.calendars, id));
      },
      child: Column(
        children: [
          for (final offered in data.followedPrinted)
            RadioListTile<String>(
              key: ValueKey('my_calendars_main_${offered.id}'),
              contentPadding: EdgeInsets.zero,
              title: Text(offered.name),
              value: offered.id,
            ),
        ],
      ),
    ),
  ];

  List<Widget> _months(
    TextTheme textTheme,
    CalendarSnapshot data,
    OfferedCalendar offered,
  ) {
    final months = monthsToAdjust(
      offered,
      data.calendar.events,
      data.choices.shifts,
      plainDay(ref.read(eventCalendarClockProvider)()),
    );
    return [
      const SizedBox(height: AppTheme.spacingLG),
      Text('Moon sighting: ${offered.name}', style: textTheme.titleLarge),
      if (months.isEmpty) const Text('No months to adjust'),
      for (final (year, month) in months)
        ..._month(textTheme, data, offered, year, month),
    ];
  }

  List<Widget> _month(
    TextTheme textTheme,
    CalendarSnapshot data,
    OfferedCalendar offered,
    int year,
    int month,
  ) {
    final shift = data.choices.shifts
        .where((s) => s.isFor(offered.id, year, month))
        .firstOrNull;
    final days = shift?.days ?? 0;
    final start = shiftedStarts(
      offered,
      data.choices.shifts,
    ).where((s) => s.year == year && s.month == month).firstOrNull;
    return [
      const SizedBox(height: AppTheme.spacingMD),
      Text('${hijriMonthName(month)} $year', style: textTheme.labelLarge),
      if (start != null) Text('Starts ${longDate(start.startsOn)}'),
      Wrap(
        spacing: AppTheme.spacingSM,
        children: [
          for (final (value, name, label) in const [
            (-1, 'earlier', 'A day earlier'),
            (0, 'printed', 'As printed'),
            (1, 'later', 'A day later'),
          ])
            ChoiceChip(
              key: ValueKey(
                'my_calendars_shift_${offered.id}_${year}_${month}_$name',
              ),
              label: Text(label),
              selected: days == value,
              onSelected: (_) => _save(
                () => _choices.shiftMonth(
                  data.calendar.calendars,
                  MonthShift(offered.id, year, month, value),
                ),
              ),
            ),
        ],
      ),
    ];
  }
}
