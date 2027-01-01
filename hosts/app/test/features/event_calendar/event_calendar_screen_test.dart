import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:table_calendar/table_calendar.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/core/widgets/sign_in_invite.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_screen.dart';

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

const _green = AppTheme.celebrationGreen;
const _black = AppTheme.mourningBlack;

Finder _in(String key, Finder what) =>
    find.descendant(of: byKey(key), matching: what);

String _title(WidgetTester tester) =>
    tester.widget<Text>(byKey('event_calendar_month_title')).data!;

/// What the day number of [iso] stands on: no colour, one, or two halves.
Set<Color> _behind(WidgetTester tester, String iso) {
  final number = _in(
    'event_calendar_day_$iso',
    find.text('${DateTime.parse(iso).day}'),
  );
  final box =
      tester
              .widget<Container>(
                find
                    .ancestor(of: number, matching: find.byType(Container))
                    .first,
              )
              .decoration!
          as BoxDecoration;
  return {?box.color, ...?box.gradient?.colors};
}

/// The key of the class time on the sample's today, whatever the phone's zone.
String _todaysClass(WidgetTester tester) => find
    .byWidgetPredicate(
      (w) =>
          w.key is ValueKey<String> &&
          (w.key! as ValueKey<String>).value.startsWith(
            'event_calendar_class_7_2027-06-15_',
          ),
    )
    .evaluate()
    .map((e) => (e.widget.key! as ValueKey<String>).value)
    .single;

void main() {
  _views();
  _marks();
  _offers();

  testWidgets('TC-CAL-R7-03 opening the screen fetches once, and again when '
      'Home already keeps the calendar', (tester) async {
    final repository = FakeRepository(screenCalendar());
    await pumpCalendar(tester, repository: repository);
    expect(repository.fetched, 1);

    final context = tester.element(find.byType(EventCalendarScreen));
    final kept = ProviderScope.containerOf(
      context,
    ).listen(eventCalendarProvider, (_, _) {});
    addTearDown(kept.close);
    Navigator.of(context).push(
      MaterialPageRoute<void>(builder: (_) => const EventCalendarScreen()),
    );
    await tester.pumpAndSettle();
    expect(repository.fetched, 2);
  });

  testWidgets('a failure Home met earlier is not shown while the screen '
      'fetches', (tester) async {
    final repository = FakeRepository(screenCalendar())
      ..failure = StateError('offline');
    await pumpCalendar(tester, repository: repository);
    final context = tester.element(find.byType(EventCalendarScreen));
    repository
      ..failure = null
      ..hold = Completer();
    Navigator.of(context).push(
      MaterialPageRoute<void>(builder: (_) => const EventCalendarScreen()),
    );
    await tester.pump();
    await tester.pump(const Duration(seconds: 1));
    expect(find.text('Retry'), findsNothing);
    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    repository.hold!.complete();
    await tester.pumpAndSettle();
    expect(inside(_panel, 'Example occasion C'), findsOneWidget);
  });

  testWidgets('TC-CAL-R1-01 the selected day lists events and class times, '
      'each with an icon and a kind label', (tester) async {
    await pumpCalendar(tester);

    expect(inside(_panel, 'Occasion'), findsOneWidget);
    expect(inside(_panel, 'Example occasion C'), findsOneWidget);
    expect(inside(_panel, 'Class'), findsWidgets);
    expect(inside(_panel, 'EX1'), findsOneWidget);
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
    expect(inside(agenda, 'EX1'), findsNWidgets(5));
    expect(byKey(_panel), findsNothing);
  });

  testWidgets('TC-CAL-R1-03 a screen reader gets each day its Hijri date and '
      'events', (tester) async {
    final handle = tester.ensureSemantics();
    await pumpCalendar(tester);

    expect(
      find.bySemanticsLabel(
        RegExp(
          'Tuesday, June 15, 2027.*10 Muharram 1449.*Occasion, mourning: Example '
          'occasion C.*Class: EX1',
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
    expect(inCell(find.byIcon(Icons.flag)), findsOneWidget);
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
    expect(inside(_panel, 'EX1'), findsOneWidget);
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
    testWidgets('every view and the detail hold at text size 2.0 on a $name', (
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
      await tapKey(tester, 'event_calendar_view_week');
      expect(tester.takeException(), isNull);
      await tapKey(tester, 'event_calendar_view_day');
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

void _views() {
  // Android's buttons are 48 high; they lie over the foot of the page.
  const bar = 48.0;
  const above = 600.0 - bar;

  for (final view in ['month', 'week', 'day', 'agenda']) {
    testWidgets('the last item of the $view view ends above the phone\'s own '
        'bar', (tester) async {
      await pumpCalendar(tester, window: const Size(400, 600), systemBar: bar);
      await tapKey(tester, 'event_calendar_view_$view');

      expect(
        await endOf(tester, 'event_calendar_screen_list'),
        lessThanOrEqualTo(above),
      );
    });
  }

  for (final view in ['month', 'week', 'day', 'agenda']) {
    testWidgets('TC-CAL-R62-01 a tap on a class in the $view view opens its '
        'class page', (tester) async {
      await pumpCalendar(tester);
      await tapKey(tester, 'event_calendar_view_$view');

      await tapKey(tester, _todaysClass(tester));

      expect(tester.takeException(), isNull);
      expect(find.text('class page 7'), findsOneWidget);
    });
  }

  testWidgets('an event and My calendars end above the phone\'s own bar', (
    tester,
  ) async {
    await pumpCalendar(
      tester,
      window: const Size(400, 600),
      systemBar: bar,
      textScale: 2,
    );
    await tapKey(tester, 'event_calendar_my_calendars');
    expect(await endOf(tester, 'my_calendars_sheet'), lessThanOrEqualTo(above));
    await tapKey(tester, 'my_calendars_close');

    await tapKey(tester, 'event_calendar_view_agenda');
    await tapKey(tester, 'event_calendar_event_example-occasion-c_2027-06-15');
    expect(
      await endOf(tester, 'event_calendar_detail'),
      lessThanOrEqualTo(above),
    );
  });

  testWidgets('TC-CAL-R46-01 Month, Week, Day and Agenda are offered, Month '
      'first', (tester) async {
    await pumpCalendar(tester);
    final chips = tester.widgetList<ChoiceChip>(find.byType(ChoiceChip));
    expect(
      [for (final c in chips) ((c.label as Text).data, c.selected)],
      [('Month', true), ('Week', false), ('Day', false), ('Agenda', false)],
    );
  });

  testWidgets('TC-CAL-R47-01 Week shows Sunday to Saturday with dates, events '
      'and class times', (tester) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_week');

    expect(_title(tester), '13 to 19 Jun 2027');
    for (var day = 13; day <= 19; day++) {
      final key = 'event_calendar_week_2027-06-$day';
      expect(inside(key, '$day June 2027'), findsOneWidget);
      expect(inside(key, '${day - 5} Muharram 1449'), findsWidgets);
    }
    expect(byKey('event_calendar_week_2027-06-12'), findsNothing);
    expect(byKey('event_calendar_week_2027-06-20'), findsNothing);
    const tuesday = 'event_calendar_week_2027-06-15';
    expect(inside(tuesday, 'Example occasion C'), findsOneWidget);
    expect(inside(tuesday, 'EX1'), findsOneWidget);
    expect(
      inside('event_calendar_week_2027-06-16', 'Nothing on this day'),
      findsOneWidget,
    );
  });

  testWidgets('TC-CAL-R47-02 a week across two months holds both', (
    tester,
  ) async {
    await pumpCalendar(
      tester,
      repository: FakeRepository(
        screenCalendar(
          answer: answerWith([
            occasion('late-june', '2027-06-30'),
            occasion('early-july', '2027-07-02'),
          ]),
        ),
      ),
    );
    await _selectDay(tester, '2027-06-29');
    await tapKey(tester, 'event_calendar_view_week');
    void expectWeek() {
      expect(_title(tester), '27 Jun to 3 Jul 2027');
      expect(inside('event_calendar_week_2027-06-29', 'EX1'), findsOneWidget);
      expect(
        inside('event_calendar_week_2027-06-30', 'late-june'),
        findsOneWidget,
      );
      expect(
        inside('event_calendar_week_2027-07-02', 'early-july'),
        findsOneWidget,
      );
    }

    expectWeek();
    await tapKey(tester, 'event_calendar_view_month');
    await _goToMonth(tester, 1);
    await tapKey(tester, 'event_calendar_view_week');
    expectWeek();
  });

  testWidgets('TC-CAL-R47-03 a tap on a day of the week selects it', (
    tester,
  ) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_week');
    await tester.tap(find.text('Friday 18 June 2027'));
    await tester.pumpAndSettle();
    await tapKey(tester, 'event_calendar_view_week');
    final chosen = tester.widget<Container>(
      byKey('event_calendar_week_2027-06-18'),
    );
    expect((chosen.decoration! as BoxDecoration).color, isNotNull);

    await tapKey(tester, 'event_calendar_view_day');
    expect(inside(_panel, 'Friday 18 June 2027'), findsOneWidget);
  });

  testWidgets('a day of the week says it is selected, and is easy to tap', (
    tester,
  ) async {
    final handle = tester.ensureSemantics();
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_week');
    for (final (day, selected) in [
      ('Tuesday 15 June 2027', true),
      ('Friday 18 June 2027', false),
    ]) {
      final heading = find.ancestor(
        of: find.text(day),
        matching: find.byType(InkWell),
      );
      expect(tester.getSize(heading.first).height, greaterThanOrEqualTo(48));
      expect(
        tester.getSemantics(find.text(day)),
        isSemantics(isHeader: true, isButton: true, isSelected: selected),
      );
    }
    handle.dispose();
  });

  testWidgets('TC-CAL-R48-01 Day shows the one day in full', (tester) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_day');

    expect(find.byType(TableCalendar<void>), findsNothing);
    expect(inside(_panel, '16 June 2027'), findsNothing);
    expect(inside(_panel, 'Tuesday 15 June 2027'), findsOneWidget);
    expect(inside(_panel, '10 Muharram 1449'), findsWidgets);
    expect(inside(_panel, 'Example occasion C'), findsOneWidget);
    expect(inside(_panel, 'EX1'), findsOneWidget);
  });

  testWidgets('TC-CAL-R49-01 the arrows move by the unit of the view', (
    tester,
  ) async {
    await pumpCalendar(tester);
    for (final (view, next, back) in [
      ('week', 'Tuesday 22 June 2027', 'Tuesday 15 June 2027'),
      ('day', 'Wednesday 16 June 2027', 'Tuesday 15 June 2027'),
      ('month', 'Thursday 1 July 2027', 'Tuesday 15 June 2027'),
      ('agenda', 'Thursday 1 July 2027', 'Tuesday 15 June 2027'),
    ]) {
      Future<void> expectDay(String day) async {
        await tapKey(tester, 'event_calendar_view_day');
        expect(inside(_panel, day), findsOneWidget, reason: view);
        await tapKey(tester, 'event_calendar_view_$view');
      }

      await tapKey(tester, 'event_calendar_view_$view');
      await tapKey(tester, 'event_calendar_next_month');
      await expectDay(next);
      await tapKey(tester, 'event_calendar_previous_month');
      await expectDay(back);
    }
  });

  testWidgets('TC-CAL-R49-02 Today goes back to today', (tester) async {
    await pumpCalendar(tester);
    expect(byKey('event_calendar_today'), findsNothing);
    for (final view in ['month', 'week', 'day', 'agenda']) {
      await tapKey(tester, 'event_calendar_view_$view');
      await tapKey(tester, 'event_calendar_next_month');
      await tapKey(tester, 'event_calendar_today');
      expect(byKey('event_calendar_today'), findsNothing, reason: view);
    }
    await tapKey(tester, 'event_calendar_view_day');
    expect(inside(_panel, 'Tuesday 15 June 2027'), findsOneWidget);
  });

  testWidgets('TC-CAL-R49-03 the arrows stop at the last day', (tester) async {
    await pumpCalendar(tester);
    await _goToMonth(tester, 30);
    await _selectDay(tester, '2029-12-28');
    await tapKey(tester, 'event_calendar_view_week');
    await tapKey(tester, 'event_calendar_next_month');
    expect(_title(tester), '30 Dec 2029 to 5 Jan 2030');

    // A day after the last cannot be selected.
    await tester.tap(find.text('Thursday 3 January 2030'));
    await tester.pumpAndSettle();
    expect(
      (tester
                  .widget<Container>(byKey('event_calendar_week_2029-12-31'))
                  .decoration!
              as BoxDecoration)
          .color,
      AppTheme.selectedDay,
    );

    IconButton next() => tester.widget(byKey('event_calendar_next_month'));
    expect(next().onPressed, isNull);
    await tapKey(tester, 'event_calendar_view_day');
    expect(inside(_panel, 'Monday 31 December 2029'), findsOneWidget);
    expect(next().onPressed, isNull);
  });

  testWidgets('TC-CAL-R50-01 the selected day stays through every view', (
    tester,
  ) async {
    await pumpCalendar(tester);
    await _selectDay(tester, '2027-06-20');
    for (final view in ['week', 'day', 'agenda', 'month']) {
      await tapKey(tester, 'event_calendar_view_$view');
    }
    expect(inside(_panel, 'Sunday 20 June 2027'), findsOneWidget);
  });
}

void _marks() {
  final answer = answerWith([
    occasion('feast', '2027-06-17', mark: 'celebration'),
    occasion('both-green', '2027-06-18', mark: 'celebration'),
    occasion('both-black', '2027-06-18', mark: 'mourning'),
    occasion('Martyrdom of nobody', '2027-06-16'),
  ]);
  FakeRepository repository() => FakeRepository(screenCalendar(answer: answer));

  testWidgets('TC-CAL-R51-01, R53-01, R54-02, R55-02 the date is green, black, '
      'both or neither', (tester) async {
    await pumpCalendar(tester, repository: repository());

    expect(_behind(tester, '2027-06-17'), {_green});
    expect(_behind(tester, '2027-06-15'), {_black});
    expect(_behind(tester, '2027-06-18'), {_green, _black});
    expect(_behind(tester, '2027-06-16'), isEmpty);
    expect(_behind(tester, '2027-06-20'), isEmpty);

    const both = 'event_calendar_day_2027-06-18';
    expect(_in(both, markIcon(Icons.star, _green)), findsOneWidget);
    expect(_in(both, markIcon(Icons.flag, _black)), findsOneWidget);
    expect(
      _in(
        'event_calendar_day_2027-06-16',
        markIcon(Icons.mosque_outlined, AppTheme.mediumText),
      ),
      findsOneWidget,
    );

    await _selectDay(tester, '2027-06-21');
    final cell = tester.widget<Container>(
      byKey('event_calendar_day_2027-06-21'),
    );
    final box = cell.decoration! as BoxDecoration;
    expect(
      [box.color, box.border!.top.color],
      everyElement(
        isNot(
          isIn([_green, _black, AppTheme.primaryGreen, AppTheme.lightGreen]),
        ),
      ),
    );
  });

  testWidgets('TC-CAL-R51-02, R52-01 week, day, agenda and detail say and '
      'colour the mark', (tester) async {
    await pumpCalendar(tester, repository: repository());
    await tapKey(tester, 'event_calendar_view_week');
    for (final (view, holder) in [
      ('week', 'event_calendar_week_2027-06-18'),
      ('agenda', 'event_calendar_agenda'),
      ('day', _panel),
    ]) {
      if (view == 'day') {
        await tapKey(tester, 'event_calendar_view_week');
        await tester.tap(find.text('Friday 18 June 2027'));
        await tester.pumpAndSettle();
      }
      await tapKey(tester, 'event_calendar_view_$view');
      expect(_in(holder, markIcon(Icons.star, _green)), findsWidgets);
      expect(_in(holder, markIcon(Icons.flag, _black)), findsWidgets);
      expect(inside(holder, 'Occasion, celebration'), findsWidgets);
      expect(inside(holder, 'Occasion, mourning'), findsWidgets);
    }

    await tapKey(tester, 'event_calendar_event_both-green_2027-06-18');
    const detail = 'event_calendar_detail';
    expect(_in(detail, markIcon(Icons.star, _green)), findsOneWidget);
    expect(inside(detail, 'Occasion, celebration'), findsOneWidget);
  });

  testWidgets('TC-CAL-R52-01 a screen reader is told both marks of a day', (
    tester,
  ) async {
    final handle = tester.ensureSemantics();
    await pumpCalendar(tester, repository: repository());
    expect(
      find.bySemanticsLabel(
        RegExp(
          'June 18, 2027.*Occasion, mourning: Example both-black.*Occasion, '
          'celebration: Example both-green',
          dotAll: true,
        ),
      ),
      findsOneWidget,
    );
    handle.dispose();
  });

  testWidgets('TC-CAL-R55-01 a quiz, an event and a class are neither green '
      'nor black', (tester) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_agenda');
    for (final icon in [Icons.quiz_outlined, Icons.school_outlined]) {
      expect(markIcon(icon, AppTheme.mediumText), findsWidgets);
      expect(
        find.byIcon(icon).evaluate().length,
        markIcon(icon, AppTheme.mediumText).evaluate().length,
      );
    }
    await tapKey(tester, 'event_calendar_event_example-quiz-a_2027-06-20');
    expect(
      _in(
        'event_calendar_detail',
        markIcon(Icons.quiz_outlined, AppTheme.mediumText),
      ),
      findsOneWidget,
    );
    await tester.pageBack();
    await tester.pumpAndSettle();
    await tapKey(tester, 'event_calendar_next_month');
    expect(
      _in(
        'event_calendar_agenda',
        markIcon(Icons.event_outlined, AppTheme.mediumText),
      ),
      findsOneWidget,
    );
  });
}

void _offers() {
  FakeChoices onlyThree() => FakeChoices()
    ..saved = const CalendarChoices(
      followed: ['tsr', 'example-three'],
      main: 'example-three',
      shifts: [],
    );

  testWidgets('TC-CAL-R61-01 a month without dates offers the calendars that '
      'have some, and Follow shows them', (tester) async {
    final choices = onlyThree();
    await pumpCalendar(tester, choices: choices);
    expect(
      find.text('Example calendar one has dates for June 2027'),
      findsOneWidget,
    );
    expect(
      find.text('Example calendar two has dates for June 2027'),
      findsOneWidget,
    );
    expect(find.textContaining('Example occasion C'), findsNothing);

    await tapKey(tester, 'event_calendar_follow_example-one_2027_6');
    expect(choices.saved!.followed, contains('example-one'));
    expect(inside(_panel, 'Example occasion C'), findsOneWidget);
    expect(find.textContaining('has dates for'), findsNothing);
  });

  testWidgets('TC-CAL-R61-03 a choice that cannot be saved says so', (
    tester,
  ) async {
    await pumpCalendar(tester, choices: onlyThree()..failSaves = true);
    await tapKey(tester, 'event_calendar_follow_example-one_2027_6');
    expect(find.textContaining('could not be saved'), findsOneWidget);
    expect(find.textContaining('Example occasion C'), findsNothing);
  });

  testWidgets('TC-CAL-R47-04 a week names the month without dates, also when '
      'the selected day is in the other', (tester) async {
    await pumpCalendar(tester, choices: onlyThree());
    // Example three has its one date in September.
    await _goToMonth(tester, 3);
    await _selectDay(tester, '2027-09-01');
    await tapKey(tester, 'event_calendar_view_week');
    expect(_title(tester), '29 Aug to 4 Sep 2027');
    expect(
      find.text('Example calendar three has no dates for August 2027'),
      findsOneWidget,
    );
    expect(
      find.text('Example calendar one has dates for August 2027'),
      findsOneWidget,
    );
    expect(find.textContaining('for September 2027'), findsNothing);

    await tapKey(tester, 'event_calendar_view_month');
    await _selectDay(tester, '2027-09-30');
    await tapKey(tester, 'event_calendar_view_week');
    expect(
      find.text('Example calendar three has no dates for October 2027'),
      findsOneWidget,
    );
  });
}
