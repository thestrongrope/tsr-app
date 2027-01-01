import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// Finders for the screens of team meetings (issue 200).
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class MeetingsScreenObject {
  const MeetingsScreenObject(this.$);

  final PatrolIntegrationTester $;

  Finder _keyStarting(String prefix) => find.byWidgetPredicate((w) {
    final key = w.key;
    return key is ValueKey<String> && key.value.startsWith(prefix);
  });

  PatrolFinder get scheduleForTeam => $(_keyStarting('schedule-team-'));
  PatrolFinder get scheduleForGroup => $(_keyStarting('schedule-group-'));

  PatrolFinder get date => $(const ValueKey<String>('form-date'));
  PatrolFinder get dateByTyping => $(Icons.edit_outlined);
  PatrolFinder get dateField => $(DatePickerDialog).$(TextField);
  PatrolFinder get dateDone => $(DatePickerDialog).$('OK');
  PatrolFinder get repeat => $(const ValueKey<String>('form-repeat'));
  PatrolFinder get everyWeek => $('Every week');
  PatrolFinder get schedule => $(const ValueKey<String>('form-save'));

  PatrolFinder get change => $(const ValueKey<String>('meeting-change'));
  PatrolFinder get cancel => $(const ValueKey<String>('meeting-cancel'));
  PatrolFinder get record => $(const ValueKey<String>('meeting-record'));
  PatrolFinder get add => $(const ValueKey<String>('meeting-add'));
  PatrolFinder markPresent(String name) => $(find.byTooltip('$name: Present'));
  PatrolFinder get minutes => $(const ValueKey<String>('record-minutes'));
  PatrolFinder get save => $(const ValueKey<String>('record-save'));

  PatrolFinder get dayView =>
      $(const ValueKey<String>('event_calendar_view_day'));
  PatrolFinder get previousDay =>
      $(const ValueKey<String>('event_calendar_previous_month'));

  /// A meeting of [name] among the hours of the Day view.
  Finder inHours(String name) => find.descendant(
    of: find.byKey(const ValueKey<String>('event_calendar_hours')),
    matching: find.textContaining(name, findRichText: true),
  );
}
