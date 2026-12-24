import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';

import 'screen_harness.dart';

Future<void> _open(WidgetTester tester) =>
    tapKey(tester, 'event_calendar_my_calendars');

SwitchListTile _switch(WidgetTester tester, String id) =>
    tester.widget<SwitchListTile>(byKey('my_calendars_follow_$id'));

void main() {
  testWidgets('TC-CAL-R31-01 lists every offered calendar, in order, by name, '
      'with the period its dates cover', (tester) async {
    await pumpCalendar(tester);
    await _open(tester);

    final tops = [
      for (final id in ['tsr', 'example-one', 'example-two', 'example-three'])
        tester.getTopLeft(byKey('my_calendars_follow_$id')).dy,
    ];
    expect(tops, [...tops]..sort());
    expect(inside('my_calendars_follow_tsr', 'TSR'), findsOneWidget);
    expect(
      inside('my_calendars_follow_example-one', '20 Apr 2027 to 16 Aug 2027'),
      findsOneWidget,
    );
    expect(
      inside('my_calendars_follow_example-three', '9 Sep 2027 to 9 Sep 2027'),
      findsOneWidget,
    );
  });

  testWidgets('TC-CAL-R32-01 the last calendar followed cannot be turned off', (
    tester,
  ) async {
    final choices = FakeChoices();
    await pumpCalendar(tester, choices: choices);
    await _open(tester);
    await tapKey(tester, 'my_calendars_follow_tsr');

    expect(choices.saved!.followed, ['example-one']);
    expect(_switch(tester, 'example-one').onChanged, isNull);
    expect(
      inside('my_calendars_follow_example-one', 'One calendar must stay on'),
      findsOneWidget,
    );
    expect(_switch(tester, 'tsr').onChanged, isNotNull);
  });

  testWidgets('the main calendar is chosen only between two or more followed '
      'printed calendars', (tester) async {
    final choices = FakeChoices();
    await pumpCalendar(tester, choices: choices);
    await _open(tester);
    expect(byKey('my_calendars_main_example-one'), findsNothing);

    await tapKey(tester, 'my_calendars_follow_example-two');
    await tapKey(tester, 'my_calendars_main_example-two');
    await tapKey(tester, 'my_calendars_close');

    expect(choices.saved!.main, 'example-two');
    expect(
      inside('event_calendar_main_calendar', 'Example calendar two'),
      findsOneWidget,
    );
  });

  testWidgets('the main calendar name opens the sheet, and a month moved '
      'earlier and back to as printed is saved at once', (tester) async {
    final choices = FakeChoices();
    await pumpCalendar(tester, choices: choices);
    await tapKey(tester, 'event_calendar_main_calendar');

    await tapKey(tester, 'my_calendars_shift_example-one_1449_1_earlier');
    expect(choices.saved!.shifts.single.days, -1);
    await tapKey(tester, 'my_calendars_shift_example-one_1449_1_printed');
    expect(choices.saved!.shifts, isEmpty);
    expect(byKey('my_calendars_shift_example-one_1448_11_later'), findsNothing);
  });

  testWidgets('TC-CAL-R41-01 says the choices stay on this device', (
    tester,
  ) async {
    await pumpCalendar(tester);
    await _open(tester);

    expect(
      find.text(
        'Kept on this device only. Another device, a new phone or a reinstall '
        'starts from the default.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('a choice that cannot be saved says so and is put back', (
    tester,
  ) async {
    final choices = FakeChoices()..failSaves = true;
    await pumpCalendar(tester, choices: choices);
    await _open(tester);
    await tapKey(tester, 'my_calendars_follow_example-two');

    expect(find.textContaining('could not be saved'), findsOneWidget);
    expect(_switch(tester, 'example-two').value, isFalse);
  });

  testWidgets('the sheet holds at text size 2.0 on a narrow phone', (
    tester,
  ) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['tsr', 'example-one', 'example-two', 'example-three'],
        main: 'example-one',
        shifts: [MonthShift('example-one', 1449, 1, 1)],
      );
    await pumpCalendar(
      tester,
      choices: choices,
      window: const Size(320, 640),
      textScale: 2,
    );
    await _open(tester);
    expect(tester.takeException(), isNull);
    await tapKey(tester, 'my_calendars_shift_example-two_1449_4_later');
    expect(tester.takeException(), isNull);
  });
}
