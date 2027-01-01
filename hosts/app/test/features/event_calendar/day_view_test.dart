import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'screen_harness.dart';

const _panel = 'event_calendar_day_panel';
const _hours = 'event_calendar_hours';
const _tuesday = 'Tuesday 15 June 2027';

Finder get _todaysClass => find.byWidgetPredicate(
  (widget) =>
      widget.key is ValueKey<String> &&
      (widget.key! as ValueKey<String>).value.startsWith(
        'event_calendar_class_7_2027-06-15_',
      ),
);

void main() {
  testWidgets('TC-R72-01 the Day view has the occasion above the hours and the '
      'class on them', (tester) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_day');

    final hours = byKey(_hours);
    expect(inside(_panel, _tuesday), findsOneWidget);
    expect(inside(_panel, '10 Muharram 1449'), findsWidgets);
    expect(
      tester.getBottomLeft(inside(_panel, 'Example occasion C')).dy,
      lessThan(tester.getTopLeft(hours).dy),
    );
    expect(find.descendant(of: hours, matching: _todaysClass), findsOneWidget);
    expect(byKey('event_calendar_now'), findsOneWidget);
  });

  testWidgets('TC-R74-01 a class is one hour long in the Day view', (
    tester,
  ) async {
    await pumpCalendar(tester);
    await tapKey(tester, 'event_calendar_view_day');

    final hour =
        tester.getTopLeft(find.text('7 AM')).dy -
        tester.getTopLeft(find.text('6 AM')).dy;
    expect(tester.getSize(_todaysClass).height, closeTo(hour, 0.5));
  });

  for (final (view, day) in [
    ('month', _tuesday),
    ('week', 'Friday 18 June 2027'),
    ('agenda', 'Sunday 20 June 2027'),
  ]) {
    testWidgets('TC-R73-01 a tap on a day\'s heading in the $view view opens '
        'that day in the Day view', (tester) async {
      await pumpCalendar(tester);
      await tapKey(tester, 'event_calendar_view_$view');

      await tester.tap(find.text(day));
      await tester.pumpAndSettle();

      expect(byKey(_hours), findsOneWidget);
      expect(inside(_panel, day), findsOneWidget);
    });
  }

  testWidgets(
    'TC-R73-01 a screen reader is told the month view\'s heading is a '
    'button',
    (tester) async {
      final handle = tester.ensureSemantics();
      await pumpCalendar(tester);

      expect(
        tester.getSemantics(find.text(_tuesday)),
        isSemantics(isHeader: true, isButton: true),
      );
      handle.dispose();
    },
  );

  testWidgets('TC-R73-01 the Day view opens at the top of the page', (
    tester,
  ) async {
    await pumpCalendar(tester, window: const Size(400, 600));
    await tapKey(tester, 'event_calendar_view_agenda');
    final heading = find.text('Tuesday 29 June 2027');
    await tester.ensureVisible(heading);
    await tester.pumpAndSettle();

    await tester.tap(heading);
    await tester.pumpAndSettle();

    expect(byKey('event_calendar_view_day').hitTestable(), findsOneWidget);
  });

  for (final width in [360.0, 1200.0]) {
    testWidgets('TC-R72-01 the Day view holds at text size 2.0, $width wide', (
      tester,
    ) async {
      await pumpCalendar(tester, window: Size(width, 700), textScale: 2);
      await tapKey(tester, 'event_calendar_view_day');

      expect(tester.takeException(), isNull);
      final key = tester.widget(_todaysClass).key! as ValueKey<String>;
      await tapKey(tester, key.value);
      expect(find.text('class page 7'), findsOneWidget);
    });
  }
}
