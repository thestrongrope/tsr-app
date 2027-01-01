import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_view_data.dart';
import 'package:the_strong_rope/features/event_calendar/hour_grid.dart';

import 'screen_harness.dart' show byKey;

final _day = DateTime.utc(2027, 6, 15);
const _now = 'event_calendar_now';

TimedEntry _entry(
  String title,
  int hour, [
  int minute = 0,
  Duration length = const Duration(hours: 1),
  VoidCallback? onTap,
]) => (
  key: ValueKey(title),
  start: DateTime(2027, 6, 15, hour, minute),
  length: length,
  title: title,
  look: classLook,
  onTap: onTap ?? () {},
);

Future<void> _pump(
  WidgetTester tester,
  List<TimedEntry> entries, {
  DateTime Function()? clock,
  Size window = const Size(360, 3000),
  double textScale = 1,
}) async {
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MaterialApp(
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(
          context,
        ).copyWith(textScaler: TextScaler.linear(textScale)),
        child: child!,
      ),
      home: Scaffold(
        body: SingleChildScrollView(
          child: HourGrid(
            key: const ValueKey('grid'),
            day: _day,
            clock: clock ?? () => DateTime(2027, 6, 14, 12),
            entries: entries,
          ),
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Rect _rect(WidgetTester tester, String key) => tester.getRect(byKey(key));

double _hourTop(WidgetTester tester, String label) =>
    tester.getTopLeft(find.text(label)).dy;

double _hour(WidgetTester tester) =>
    _hourTop(tester, '7 AM') - _hourTop(tester, '6 AM');

ScrollPosition _position(WidgetTester tester) => tester
    .state<ScrollableState>(
      find.descendant(of: byKey('grid'), matching: find.byType(Scrollable)),
    )
    .position;

void main() {
  testWidgets('TC-R72-01 a class at 20:00 and an entry from 20:30 stand side '
      'by side at their hours, as long as they last', (tester) async {
    await _pump(tester, [
      _entry('A', 20),
      _entry('B', 20, 30, const Duration(minutes: 90)),
    ]);
    final a = _rect(tester, 'A');
    final b = _rect(tester, 'B');
    final hour = _hour(tester);

    expect(a.top, closeTo(_hourTop(tester, '8 PM'), 0.5));
    expect(b.top, closeTo(a.top + hour / 2, 0.5));
    expect(a.height, closeTo(hour, 0.5));
    expect(b.height, closeTo(hour * 1.5, 0.5));
    expect(b.left, greaterThanOrEqualTo(a.right));
    expect(b.width, closeTo(a.width, 0.5));
    expect(find.text('6 AM'), findsOneWidget);
    expect(find.text('11 PM'), findsOneWidget);
    expect(find.text('5 AM'), findsNothing);
  });

  testWidgets('TC-R72-01 three at once share the width, and the next one has '
      'all of it', (tester) async {
    await _pump(tester, [
      _entry('A', 9),
      _entry('B', 9, 15),
      _entry('C', 9, 30),
      _entry('D', 12),
    ]);
    final [a, b, c, d] = [
      for (final key in ['A', 'B', 'C', 'D']) _rect(tester, key),
    ];

    expect(b.left, greaterThanOrEqualTo(a.right));
    expect(c.left, greaterThanOrEqualTo(b.right));
    expect(c.right, lessThanOrEqualTo(360));
    expect(d.width, closeTo(a.width * 3, 6));
  });

  testWidgets('TC-R72-01 one that starts as another ends is not beside it, and '
      'a freed column is used again', (tester) async {
    await _pump(tester, [
      _entry('A', 9),
      _entry('B', 9, 30),
      _entry('C', 10),
      _entry('D', 11),
    ]);

    expect(_rect(tester, 'C').left, closeTo(_rect(tester, 'A').left, 0.5));
    expect(_rect(tester, 'D').width, greaterThan(_rect(tester, 'A').width));
  });

  testWidgets('TC-R72-01 an entry before 6:00 opens the grid at its hour', (
    tester,
  ) async {
    await _pump(tester, [_entry('A', 4, 30)]);

    expect(find.text('4 AM'), findsOneWidget);
    expect(find.text('3 AM'), findsNothing);
    expect(
      _rect(tester, 'A').top,
      closeTo(_hourTop(tester, '4 AM') + _hour(tester) / 2, 0.5),
    );
  });

  testWidgets('TC-R72-01 an entry at 23:30 is whole: the grid runs on past '
      'midnight', (tester) async {
    await _pump(tester, [_entry('A', 23, 30)]);
    final a = _rect(tester, 'A');

    expect(a.height, closeTo(_hour(tester), 0.5));
    expect(find.text('12 AM'), findsOneWidget);
    expect(a.bottom, lessThanOrEqualTo(_rect(tester, 'grid').bottom));
  });

  testWidgets('TC-R72-01 a line marks the present time on today only, and '
      'moves with it', (tester) async {
    var now = DateTime(2027, 6, 15, 10, 30);
    await _pump(tester, const [], clock: () => now);
    final hour = _hour(tester);
    expect(
      _rect(tester, _now).center.dy,
      closeTo(_hourTop(tester, '10 AM') + hour / 2, 1),
    );

    now = DateTime(2027, 6, 15, 11);
    await tester.pump(const Duration(minutes: 1));
    expect(
      _rect(tester, _now).center.dy,
      closeTo(_hourTop(tester, '11 AM'), 1),
    );

    await _pump(tester, const [], clock: () => DateTime(2027, 6, 16, 10));
    expect(byKey(_now), findsNothing);
  });

  testWidgets(
    'TC-R72-01 before 6:00 on today the grid holds the present time',
    (tester) async {
      await _pump(tester, const [], clock: () => DateTime(2027, 6, 15, 3, 15));

      expect(find.text('3 AM'), findsOneWidget);
      expect(byKey(_now), findsOneWidget);
    },
  );

  for (final (name, entries, now, label) in [
    (
      'the first entry',
      [_entry('B', 17), _entry('A', 14)],
      DateTime(2027, 6, 15, 10),
      '2 PM',
    ),
    (
      'now, today with no entry',
      <TimedEntry>[],
      DateTime(2027, 6, 15, 13),
      '1 PM',
    ),
    (
      'its start, another day with no entry',
      <TimedEntry>[],
      DateTime(2027, 6, 14, 13),
      '6 AM',
    ),
  ]) {
    testWidgets('TC-R72-01 it opens scrolled to $name', (tester) async {
      await _pump(
        tester,
        entries,
        clock: () => now,
        window: const Size(360, 600),
      );

      expect(_hourTop(tester, label), closeTo(_rect(tester, 'grid').top, 12));
    });
  }

  testWidgets('TC-R72-01 opening at an entry near midnight stops at the end', (
    tester,
  ) async {
    await _pump(tester, [_entry('A', 23, 30)], window: const Size(360, 600));

    expect(_position(tester).pixels, _position(tester).maxScrollExtent);
    expect(byKey('A').hitTestable(), findsOneWidget);
  });

  testWidgets('TC-R72-01 a tap on a block opens it', (tester) async {
    var taps = 0;
    await _pump(tester, [
      _entry('A', 9, 0, const Duration(hours: 1), () => taps++),
    ]);

    await tester.tap(byKey('A'));

    expect(taps, 1);
  });

  for (final width in [360.0, 1200.0]) {
    testWidgets('TC-R72-01 three at once hold at text size 2.0, $width wide', (
      tester,
    ) async {
      await _pump(
        tester,
        [_entry('A', 9), _entry('B', 9), _entry('C', 9)],
        window: Size(width, 800),
        textScale: 2,
      );

      expect(tester.takeException(), isNull);
      expect(_rect(tester, 'C').right, lessThanOrEqualTo(width));
      expect(_rect(tester, 'C').right, greaterThan(width - 24));
    });
  }

  testWidgets('TC-R72-01 a screen reader reads the entries in order of time, '
      'not the empty hours', (tester) async {
    final handle = tester.ensureSemantics();
    await _pump(tester, [
      _entry('C', 10),
      _entry('B', 9, 30),
      _entry('A', 9),
    ], clock: () => DateTime(2027, 6, 15, 10));

    final read = tester.semantics
        .simulatedAccessibilityTraversal()
        .map((node) => node.label)
        .where((label) => label.isNotEmpty);

    expect(read, [
      'Class: A, 9:00 AM to 10:00 AM',
      'Class: B, 9:30 AM to 10:30 AM',
      'Class: C, 10:00 AM to 11:00 AM',
    ]);
    handle.dispose();
  });
}
