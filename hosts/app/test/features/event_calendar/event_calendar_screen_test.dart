import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:table_calendar/table_calendar.dart';
import 'package:the_strong_rope/core/widgets/sign_in_invite.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';

import 'sample.dart';
import 'screen_harness.dart';

const _panel = 'event_calendar_day_panel';

Future<void> _goToMonth(WidgetTester tester, int fromJune) async {
  final key = fromJune < 0
      ? 'event_calendar_previous_month'
      : 'event_calendar_next_month';
  for (var i = 0; i < fromJune.abs(); i++) {
    await tapKey(tester, key);
  }
}

Future<void> _selectDay(WidgetTester tester, String iso) =>
    tapKey(tester, 'event_calendar_day_$iso');

void main() {
  testWidgets('TC-CAL-R1-01 the selected day lists events and class times, '
      'each with an icon and a kind label', (tester) async {
    await pumpCalendar(tester);

    expect(inside(_panel, 'Occasion'), findsOneWidget);
    expect(inside(_panel, 'Example occasion C'), findsOneWidget);
    expect(inside(_panel, 'Class'), findsWidgets);
    expect(inside(_panel, 'Example class'), findsOneWidget);
    expect(
      find.descendant(of: byKey(_panel), matching: find.byType(Icon)),
      findsNWidgets(2),
    );
    expect(inside(_panel, '10 Muharram 1449'), findsWidgets);
    expect(find.textContaining('sunset'), findsOneWidget);
    expect(find.textContaining('Last updated 14 Jun 2027'), findsOneWidget);
  });

  testWidgets('TC-CAL-R1-02 the agenda lists the month by day, both kinds '
      'labelled', (tester) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_agenda');

    const agenda = 'event_calendar_agenda';
    expect(inside(agenda, 'Tuesday 15 June 2027'), findsOneWidget);
    expect(inside(agenda, 'Example occasion C'), findsNWidgets(1));
    expect(inside(agenda, 'Example quiz A'), findsOneWidget);
    expect(inside(agenda, 'Quiz'), findsWidgets);
    expect(inside(agenda, 'Example class'), findsNWidgets(5));
    expect(byKey(_panel), findsNothing);
  });

  testWidgets('TC-CAL-R1-03 a screen reader gets each day its Hijri date and '
      'events', (tester) async {
    final handle = tester.ensureSemantics();
    await pumpCalendar(tester);

    expect(
      find.bySemanticsLabel(
        RegExp(
          'Tuesday, June 15, 2027.*10 Muharram 1449.*Occasion: Example '
          'occasion C.*Class: Example class',
          dotAll: true,
        ),
      ),
      findsOneWidget,
    );
    handle.dispose();
  });

  testWidgets('TC-CAL-R2-01 an occasion shows its title, kind, both dates and '
      'each offered calendar, followed or not', (tester) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_event_example-occasion-c_2027-06-15');

    const detail = 'event_calendar_detail';
    expect(inside(detail, 'Example occasion C'), findsOneWidget);
    expect(inside(detail, 'Occasion'), findsOneWidget);
    expect(inside(detail, 'English date: 15 June 2027'), findsOneWidget);
    expect(inside(detail, 'Hijri date: 10 Muharram 1449'), findsOneWidget);
    expect(inside(detail, 'Example calendar one'), findsWidgets);
    expect(inside(detail, 'Example calendar two'), findsOneWidget);
    expect(inside(detail, '16 June 2027'), findsOneWidget);
    expect(inside(detail, 'Example calendar three'), findsOneWidget);
    expect(inside(detail, 'No date for this event'), findsOneWidget);
  });

  testWidgets('TC-CAL-R2-02 a quiz shows the main calendar Hijri date and no '
      'calendar list', (tester) async {
    await pumpCalendar(tester);
    await _selectDay(tester, '2027-06-20');
    await tapKey(tester, 'event_calendar_event_example-quiz-a_2027-06-20');

    const detail = 'event_calendar_detail';
    expect(inside(detail, 'Quiz'), findsWidgets);
    expect(inside(detail, 'Hijri date: 15 Muharram 1449'), findsOneWidget);
    expect(inside(detail, 'Example calendar'), findsNothing);
  });

  testWidgets('TC-CAL-R5-01 a day with an unknown Hijri month shows the '
      'English date only, the occasion still there', (tester) async {
    await pumpCalendar(tester);
    await _goToMonth(tester, 2);
    await _selectDay(tester, '2027-08-16');

    expect(inside(_panel, 'Example occasion D'), findsOneWidget);
    expect(
      inside(_panel, 'Example calendar one gives no Hijri date for this day'),
      findsOneWidget,
    );
    expect(inside('event_calendar_day_2027-08-16', '16'), findsOneWidget);
    expect(
      find.descendant(
        of: byKey('event_calendar_day_2027-08-16'),
        matching: find.byType(Text),
      ),
      findsOneWidget,
    );
  });

  testWidgets('TC-CAL-R6-01 an occasion printed a day early shows its own '
      'date and says calendars differ; a matching one does not', (
    tester,
  ) async {
    const sentence = 'Calendars can differ by a day';
    await pumpCalendar(tester);
    await _goToMonth(tester, -1);
    await _selectDay(tester, '2027-05-16');

    expect(inside(_panel, '10 Dhu al-Hijjah 1448'), findsOneWidget);
    expect(inside(_panel, sentence), findsOneWidget);

    await _goToMonth(tester, -1);
    await _selectDay(tester, '2027-04-20');
    expect(inside(_panel, 'Example occasion A'), findsOneWidget);
    expect(inside(_panel, sentence), findsNothing);
  });

  testWidgets('a day of the grid shows the Hijri number and one icon per '
      'kind', (tester) async {
    await pumpCalendar(tester);

    Finder inCell(Finder what) => find.descendant(
      of: byKey('event_calendar_day_2027-06-15'),
      matching: what,
    );
    expect(inCell(find.text('15')), findsOneWidget);
    expect(inCell(find.text('10')), findsOneWidget);
    expect(inCell(find.byIcon(Icons.mosque_outlined)), findsOneWidget);
    expect(inCell(find.byIcon(Icons.school_outlined)), findsOneWidget);
    expect(inCell(find.byType(Icon)), findsNWidgets(2));
  });

  testWidgets('the detail of an occasion printed a day early says calendars '
      'differ', (tester) async {
    await pumpCalendar(tester);
    await _goToMonth(tester, -1);
    await _selectDay(tester, '2027-05-16');
    await tapKey(tester, 'event_calendar_event_example-occasion-b_2027-05-16');

    expect(
      inside('event_calendar_detail', 'Calendars can differ by a day'),
      findsOneWidget,
    );
  });

  testWidgets('a grid row grows with the text size', (tester) async {
    Future<double> gridHeight(double textScale) async {
      await pumpCalendar(tester, textScale: textScale);
      return tester.getSize(find.byType(TableCalendar<void>)).height;
    }

    final normal = await gridHeight(1);
    await tester.pumpWidget(const SizedBox());
    expect(await gridHeight(2), normal * 2);
  });

  testWidgets('a day that lost its Hijri date to the member\'s shift says '
      'they moved the month', (tester) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['example-one'],
        main: 'example-one',
        shifts: [MonthShift('example-one', 1448, 12, 1)],
      );
    await pumpCalendar(tester, choices: choices);
    await _goToMonth(tester, -1);
    await _selectDay(tester, '2027-05-08');

    expect(
      inside(
        _panel,
        'You moved Dhu al-Hijjah 1448 in Example calendar one, so this day '
        'has no Hijri date',
      ),
      findsOneWidget,
    );
    expect(inside(_panel, 'gives no Hijri date'), findsNothing);
  });

  for (final followed in [
    ['tsr', 'example-one', 'example-three'],
    ['example-three'],
  ]) {
    testWidgets('a followed printed calendar with no date at all is named, '
        'following $followed', (tester) async {
      final answer = sampleAnswer();
      (answer['events']! as List).removeWhere(
        (event) => (event as Map)['id'] == 'example-occasion-f',
      );
      final choices = FakeChoices()
        ..saved = CalendarChoices(
          followed: followed,
          main: followed.length == 1 ? followed.single : 'example-one',
          shifts: const [],
        );
      await pumpCalendar(
        tester,
        choices: choices,
        repository: FakeRepository(screenCalendar(answer: answer)),
      );

      expect(
        find.text('Example calendar three has no dates for June 2027'),
        findsOneWidget,
      );
      await tapKey(tester, 'event_calendar_view_agenda');
      expect(tester.takeException(), isNull);

      await tapKey(tester, 'event_calendar_my_calendars');
      expect(
        inside('my_calendars_follow_example-three', 'No dates yet'),
        findsOneWidget,
      );
      expect(
        inside('my_calendars_sheet', 'No months to adjust'),
        findsOneWidget,
      );
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets('a greyed day of the next month selects that day', (
    tester,
  ) async {
    await pumpCalendar(tester);
    await _goToMonth(tester, -1);
    await tester.tap(byKey('CellContent-2027-6-3'));
    await tester.pumpAndSettle();
    expect(inside(_panel, 'Thursday 3 June 2027'), findsOneWidget);

    await tester.tap(byKey('CellContent-2027-7-2'));
    await tester.pumpAndSettle();
    expect(inside(_panel, 'Friday 2 July 2027'), findsOneWidget);
  });

  testWidgets('a swipe turns the month, and back to today', (tester) async {
    await pumpCalendar(tester);
    final grid = byKey('event_calendar_day_2027-06-16');
    await tester.fling(grid, const Offset(-300, 0), 1000);
    await tester.pumpAndSettle();
    expect(inside(_panel, 'Thursday 1 July 2027'), findsOneWidget);

    await tester.fling(
      byKey('event_calendar_day_2027-07-14'),
      const Offset(300, 0),
      1000,
    );
    await tester.pumpAndSettle();
    expect(inside(_panel, 'Tuesday 15 June 2027'), findsOneWidget);
  });

  testWidgets('the detail names whose each date is', (tester) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['example-one', 'example-two'],
        main: 'example-one',
        shifts: [],
      );
    await pumpCalendar(tester, choices: choices);
    await tapKey(tester, 'event_calendar_event_example-occasion-c_2027-06-15');

    const detail = 'event_calendar_detail';
    expect(
      inside(detail, '15 June 2027 (Example calendar one)'),
      findsOneWidget,
    );
    expect(
      inside(detail, '16 June 2027 (Example calendar two)'),
      findsOneWidget,
    );
  });

  testWidgets('TC-CAL-R35-01 a shift that meets another calendar shows the '
      'occasion once, moved for that calendar only', (tester) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['example-one', 'example-two'],
        main: 'example-one',
        shifts: [MonthShift('example-one', 1449, 1, 1)],
      );
    await pumpCalendar(tester, choices: choices);
    await _selectDay(tester, '2027-06-16');

    expect(
      inside(_panel, 'Example calendar one, Example calendar two'),
      findsOneWidget,
    );
    expect(
      inside(_panel, 'Example calendar one: printed 15 Jun, moved by you'),
      findsOneWidget,
    );
    expect(inside(_panel, 'Example calendar two: printed'), findsNothing);
  });

  testWidgets('TC-CAL-R33-01 a member who never chose sees the default '
      'calendar named', (tester) async {
    await pumpCalendar(tester);

    expect(
      inside('event_calendar_main_calendar', 'Example calendar one'),
      findsOneWidget,
    );
  });

  testWidgets('TC-CAL-R37-01 a shifted month shows the printed date and moved '
      'by you in agenda, detail and header, and undo restores it', (
    tester,
  ) async {
    final choices = FakeChoices();
    await pumpCalendar(tester, choices: choices);
    await tapKey(tester, 'event_calendar_my_calendars');
    await tapKey(tester, 'my_calendars_shift_example-one_1449_1_later');
    await tapKey(tester, 'my_calendars_close');
    await tapKey(tester, 'event_calendar_view_agenda');

    expect(
      inside('event_calendar_agenda', 'Printed 15 Jun, moved by you'),
      findsOneWidget,
    );
    expect(
      find.textContaining('Moved by you: Muharram 1449, Example calendar one'),
      findsOneWidget,
    );

    await tapKey(tester, 'event_calendar_event_example-occasion-c_2027-06-16');
    expect(
      inside('event_calendar_detail', 'Printed 15 Jun, moved by you'),
      findsOneWidget,
    );
    await tester.pageBack();
    await tester.pumpAndSettle();

    await tapKey(tester, 'event_calendar_undo_example-one_1449_1');
    expect(find.textContaining('moved by you'), findsNothing);
    expect(find.textContaining('Moved by you'), findsNothing);
    expect(
      byKey('event_calendar_event_example-occasion-c_2027-06-15'),
      findsOneWidget,
    );
    expect(choices.saved!.shifts, isEmpty);
  });

  testWidgets('TC-CAL-R42-01 a followed calendar with no dates in the month is '
      'named, one with dates is not', (tester) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['tsr', 'example-one', 'example-three'],
        main: 'example-one',
        shifts: [],
      );
    await pumpCalendar(tester, choices: choices);

    const sentence = 'has no dates for June 2027';
    expect(find.text('Example calendar three $sentence'), findsOneWidget);
    expect(find.text('Example calendar one $sentence'), findsNothing);

    await tapKey(tester, 'event_calendar_view_agenda');
    expect(find.text('Example calendar three $sentence'), findsOneWidget);
  });

  testWidgets('TC-CAL-R42-02 a calendar with one occasion and no month start '
      'works as the only and main one', (tester) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['example-three'],
        main: 'example-three',
        shifts: [],
      );
    await pumpCalendar(tester, choices: choices);
    await _goToMonth(tester, 3);
    await _selectDay(tester, '2027-09-09');

    expect(inside(_panel, 'Example occasion F'), findsOneWidget);
    expect(
      inside(_panel, 'Example calendar three gives no Hijri date'),
      findsOneWidget,
    );
  });

  testWidgets('with no printed calendar followed the day says how to get a '
      'Hijri date', (tester) async {
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['tsr'],
        main: null,
        shifts: [],
      );
    await pumpCalendar(tester, choices: choices);

    expect(
      inside(_panel, 'Follow a printed calendar to see the Hijri date'),
      findsOneWidget,
    );
  });

  testWidgets('class times show before TSR publishes any calendar', (
    tester,
  ) async {
    final empty = EventCalendar(
      fetchedAt: DateTime.utc(2027, 6, 14),
      calendars: const [],
      events: const [],
      classes: const [exampleClass],
    );
    await pumpCalendar(tester, repository: FakeRepository(empty));

    expect(find.textContaining('not published'), findsOneWidget);
    expect(inside(_panel, 'Example class'), findsOneWidget);
    expect(byKey('event_calendar_my_calendars'), findsNothing);
    expect(find.textContaining('Hijri date'), findsNothing);
  });

  testWidgets('a failure with nothing saved offers Retry', (tester) async {
    final repository = FakeRepository(screenCalendar())
      ..failure = StateError('offline');
    await pumpCalendar(tester, repository: repository);
    expect(find.text('Retry'), findsOneWidget);

    repository.failure = null;
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();
    expect(inside(_panel, 'Example occasion C'), findsOneWidget);
  });

  testWidgets('a guest is invited to sign in', (tester) async {
    await pumpCalendar(tester, signedIn: false);

    expect(find.byType(SignInInvite), findsOneWidget);
    expect(byKey('event_calendar_my_calendars'), findsNothing);
  });

  for (final (name, window) in [
    ('narrow phone', const Size(320, 640)),
    ('wide window', const Size(1400, 900)),
  ]) {
    testWidgets('month, agenda and detail hold at text size 2.0 on a $name', (
      tester,
    ) async {
      final choices = FakeChoices()
        ..saved = const CalendarChoices(
          followed: ['tsr', 'example-one', 'example-two', 'example-three'],
          main: 'example-one',
          shifts: [],
        );
      await pumpCalendar(
        tester,
        choices: choices,
        window: window,
        textScale: 2,
      );
      expect(tester.takeException(), isNull);
      await tapKey(tester, 'event_calendar_view_agenda');
      expect(tester.takeException(), isNull);
      await tapKey(
        tester,
        'event_calendar_event_example-occasion-c_2027-06-15',
      );
      expect(tester.takeException(), isNull);
    });
  }
}
