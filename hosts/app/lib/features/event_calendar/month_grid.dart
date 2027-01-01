import 'dart:math';

import 'package:flutter/material.dart';
import 'package:intl/intl.dart';
import 'package:table_calendar/table_calendar.dart';

import '../../core/theme/app_theme.dart';
import '../meetings/models/meeting.dart';
import 'calendar_view_data.dart';
import 'class_times.dart';
import 'event_calendar_models.dart';
import 'shown_events.dart';

/// The month as a grid: the English day, the Hijri day and one icon per kind.
/// The selected day's list under it says the same in words.
class MonthGrid extends StatelessWidget {
  const MonthGrid({
    super.key,
    required this.data,
    required this.selected,
    required this.today,
    required this.firstDay,
    required this.lastDay,
    required this.events,
    required this.classes,
    required this.meetings,
    required this.onSelected,
  });

  final CalendarSnapshot data;
  final DateTime selected;
  final DateTime today;
  final DateTime firstDay;
  final DateTime lastDay;
  final Map<DateTime, List<ShownEvent>> events;
  final Map<DateTime, List<ClassTime>> classes;
  final Map<DateTime, List<MeetingSummary>> meetings;
  final ValueChanged<DateTime> onSelected;

  @override
  Widget build(BuildContext context) {
    final scale = max(1.0, MediaQuery.textScalerOf(context).scale(14) / 14);
    return TableCalendar<void>(
      // The pages are counted from the first day, so new bounds need a new one.
      key: ValueKey('${isoDate(firstDay)} ${isoDate(lastDay)}'),
      firstDay: firstDay,
      lastDay: lastDay,
      focusedDay: selected,
      currentDay: today,
      headerVisible: false,
      availableGestures: AvailableGestures.horizontalSwipe,
      pageAnimationEnabled: !MediaQuery.disableAnimationsOf(context),
      rowHeight: 58 * scale,
      daysOfWeekHeight: 20 * scale,
      onDaySelected: (day, _) => onSelected(day),
      // Also called while the grid follows [selected] itself; only a swipe
      // chooses a day.
      onPageChanged: (month) {
        if (!sameMonth(month, selected)) {
          onSelected(sameMonth(month, today) ? today : month);
        }
      },
      calendarBuilders: CalendarBuilders<void>(
        dowBuilder: (context, day) => ExcludeSemantics(
          child: FittedBox(
            fit: BoxFit.scaleDown,
            child: Text(DateFormat.E().format(day)),
          ),
        ),
        prioritizedBuilder: (context, day, _) => _cell(context, day),
        // The package hides the cell's own content from screen readers, so
        // the Hijri date and events are said by this layer beside it.
        markerBuilder: (context, day, _) => sameMonth(day, selected)
            ? Positioned.fill(
                child: Semantics(
                  label: _spoken(day),
                  selected: isSameDay(day, selected),
                  child: const SizedBox.expand(),
                ),
              )
            : null,
      ),
    );
  }

  String _spoken(DateTime day) {
    final hijri = data.hijriOf(day);
    return [
      if (hijri != null) hijriText(hijri.year, hijri.month, hijri.day),
      for (final shown in events[day] ?? const <ShownEvent>[])
        '${lookOf(shown.event).label}: ${shown.event.title}',
      for (final time in classes[day] ?? const <ClassTime>[])
        '${classLook.label}: ${time.code}',
      for (final meeting in meetings[day] ?? const <MeetingSummary>[])
        '${meetingLookOf(meeting).label}: ${meeting.name}',
    ].join(', ');
  }

  Widget _cell(BuildContext context, DateTime day) {
    if (!sameMonth(day, selected)) {
      return Center(
        child: FittedBox(
          fit: BoxFit.scaleDown,
          child: Text(
            '${day.day}',
            style: const TextStyle(color: AppTheme.lightText),
          ),
        ),
      );
    }
    final hijri = data.hijriOf(day);
    final looks = {
      for (final shown in events[day] ?? const <ShownEvent>[])
        lookOf(shown.event),
      if (classes.containsKey(day)) classLook,
      if (meetings.containsKey(day)) meetingLook,
    };
    final marks = {
      for (final shown in events[day] ?? const <ShownEvent>[])
        ?shown.event.mark,
    };
    final chosen = isSameDay(day, selected);
    return Container(
      key: ValueKey('event_calendar_day_${isoDate(day)}'),
      margin: const EdgeInsets.all(2),
      decoration: BoxDecoration(
        color: chosen ? AppTheme.selectedDay : null,
        borderRadius: BorderRadius.circular(AppTheme.radiusSM),
        border: chosen
            ? Border.all(color: AppTheme.mediumText, width: 2)
            : isSameDay(day, today)
            ? Border.all(color: AppTheme.mediumText)
            : null,
      ),
      child: FittedBox(
        fit: BoxFit.scaleDown,
        child: Column(
          children: [
            _DayNumber(day: day.day, marks: marks),
            if (hijri != null)
              Text(
                '${hijri.day}',
                style: const TextStyle(
                  fontSize: 11,
                  color: AppTheme.mediumText,
                ),
              ),
            if (looks.isNotEmpty)
              Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  for (final look in looks)
                    Icon(look.icon, size: 12, color: look.color),
                ],
              ),
          ],
        ),
      ),
    );
  }
}

/// The English day, on green for celebration, black for mourning, and half of
/// each for both.
class _DayNumber extends StatelessWidget {
  const _DayNumber({required this.day, required this.marks});

  final int day;
  final Set<EventMark> marks;

  @override
  Widget build(BuildContext context) {
    final colors = [
      if (marks.contains(EventMark.celebration)) AppTheme.celebrationGreen,
      if (marks.contains(EventMark.mourning)) AppTheme.mourningBlack,
    ];
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8),
      decoration: BoxDecoration(
        color: colors.length == 1 ? colors.single : null,
        gradient: colors.length == 2
            ? LinearGradient(
                colors: [colors[0], colors[0], colors[1], colors[1]],
                stops: const [0, 0.5, 0.5, 1],
              )
            : null,
        borderRadius: BorderRadius.circular(AppTheme.radiusSM),
      ),
      child: Text(
        '$day',
        style: TextStyle(
          fontWeight: FontWeight.w600,
          color: colors.isEmpty ? AppTheme.darkText : Colors.white,
        ),
      ),
    );
  }
}
