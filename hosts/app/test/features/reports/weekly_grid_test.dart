import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/reports/models/conduction_report.dart';
import 'package:the_strong_rope/features/reports/models/weekly_report.dart';
import 'package:the_strong_rope/features/reports/widgets/weekly_grid.dart';

/// [perMonth] weeks in each of [months].
List<WeeklyWeek> _weeks(List<String> months, {int perMonth = 4}) => [
  for (final month in months)
    for (var i = 1; i <= perMonth; i++)
      WeeklyWeek(
        month: month,
        label: 'Wk $i',
        from: '2020-01-05',
        to: '2020-01-11',
      ),
];

WeeklyClass _class(int id, List<WeeklyCell> cells, {String? teacher}) =>
    WeeklyClass(
      classId: id,
      level: 'LEVEL-$id',
      className: 'CR-G-${100 + id}',
      teacher: teacher ?? 'Teacher $id',
      weeks: cells,
    );

List<WeeklyCell> _held(int count) => [
  for (var i = 0; i < count; i++)
    const WeeklyCell(status: WeekStatus.held, sessions: 1),
];

Future<void> _pump(
  WidgetTester tester,
  List<WeeklyWeek> weeks,
  List<WeeklyClass> classes, {
  Size size = const Size(1280, 800),
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MaterialApp(
      home: Scaffold(
        body: SingleChildScrollView(
          child: WeeklyGrid(weeks: weeks, classes: classes),
        ),
      ),
    ),
  );
}

Finder _cell(int classId, int week) => find.byKey(ValueKey('$classId-$week'));

void main() {
  testWidgets('TC-WEEKLY-R1-01 a row for each class and a column for each '
      'week of the range', (tester) async {
    final weeks = _weeks(['Oct-2026', 'Nov-2026', 'Dec-2026']);
    await _pump(tester, weeks, [
      for (var id = 1; id <= 3; id++) _class(id, _held(weeks.length)),
    ]);

    for (var id = 1; id <= 3; id++) {
      expect(find.text('CR-G-${100 + id}'), findsOneWidget);
      for (var week = 0; week < weeks.length; week++) {
        expect(_cell(id, week), findsOneWidget);
      }
      expect(_cell(id, weeks.length), findsNothing);
    }
    expect(find.text('Wk 1'), findsNWidgets(3));
    expect(find.text('Wk 4'), findsNWidgets(3));
  });

  testWidgets('TC-WEEKLY-R2-01 each month heading spans its own weeks and '
      'each row shows the code, level and teacher', (tester) async {
    final weeks = [
      ..._weeks(['Oct-2026'], perMonth: 5),
      ..._weeks(['Nov-2026'], perMonth: 1),
    ];
    await _pump(tester, weeks, [_class(1, _held(weeks.length))]);

    for (final (month, first, last) in [
      ('Oct-2026', 0, 4),
      ('Nov-2026', 5, 5),
    ]) {
      final heading = tester.getRect(find.byKey(ValueKey('month-$month')));
      expect(heading.left, tester.getRect(_cell(1, first)).left);
      expect(heading.right, tester.getRect(_cell(1, last)).right);
      expect(find.text(month), findsOneWidget);
      // "Dec-2026" is 56 wide in the app's font; the test font is wider.
      expect(tester.getSize(find.text(month)).width, greaterThanOrEqualTo(56));
    }
    final row = tester.getCenter(_cell(1, 0)).dy;
    for (final text in ['CR-G-101', 'LEVEL-1', 'Teacher 1']) {
      expect(tester.getCenter(find.text(text)).dy, row, reason: text);
    }
  });

  testWidgets('TC-WEEKLY-R3-01 at the end of a year the last week and the '
      'class code are both on screen', (tester) async {
    final weeks = _weeks([for (var m = 1; m <= 12; m++) 'M$m-2026']);
    await _pump(tester, weeks, [_class(1, _held(weeks.length))]);
    final window = Offset.zero & const Size(1280, 800);
    final last = _cell(1, weeks.length - 1);
    expect(window.overlaps(tester.getRect(last)), isFalse);
    final code = tester.getRect(find.text('CR-G-101'));

    await tester.ensureVisible(last);
    await tester.pumpAndSettle();

    expect(last.hitTestable(), findsOneWidget);
    expect(find.text('CR-G-101').hitTestable(), findsOneWidget);
    expect(tester.getRect(find.text('CR-G-101')), code);
  });

  testWidgets('TC-WEEKLY-R4-01 held, held twice, not held and not filled '
      'differ by icon and by what a screen reader says', (tester) async {
    final semantics = tester.ensureSemantics();
    await _pump(tester, _weeks(['Oct-2026'], perMonth: 5), [
      _class(1, const [
        WeeklyCell(status: WeekStatus.held, sessions: 1),
        WeeklyCell(status: WeekStatus.held, sessions: 2),
        WeeklyCell(status: WeekStatus.notHeld, sessions: 0),
        WeeklyCell(status: WeekStatus.notFilled, sessions: 0),
        // A count belongs to a held week only, as on the cards.
        WeeklyCell(status: WeekStatus.notHeld, sessions: 2),
      ]),
    ]);

    IconData? icon(int week) => tester
        .widget<Icon>(
          find.descendant(of: _cell(1, week), matching: find.byType(Icon)),
        )
        .icon;
    expect(icon(0), icon(1));
    expect({icon(0), icon(2), icon(3)}, hasLength(3));
    for (final (week, label) in const [
      (0, 'Conducted'),
      (1, 'Conducted (2)'),
      (2, 'Not Conducted'),
      (3, 'Not filled'),
    ]) {
      expect(
        tester.getSemantics(_cell(1, week)).label,
        'CR-G-101, Oct-2026 Wk ${week + 1}: $label',
      );
    }
    expect(
      find.descendant(of: _cell(1, 1), matching: find.text('2')),
      findsOneWidget,
    );
    expect(
      find.descendant(of: _cell(1, 0), matching: find.byType(Text)),
      findsNothing,
    );
    expect(
      find.descendant(of: _cell(1, 4), matching: find.byType(Text)),
      findsNothing,
    );
    // The legend.
    for (final word in ['Conducted', 'Not Conducted', 'Not filled']) {
      expect(find.text(word), findsOneWidget);
    }
    semantics.dispose();
  });

  testWidgets('only the rows in sight are built, and the codes and weeks '
      'scroll together from either side', (tester) async {
    await _pump(tester, _weeks(['Oct-2026']), [
      for (var id = 1; id <= 160; id++) _class(id, _held(4)),
    ]);
    expect(_cell(160, 0), findsNothing);
    expect(find.text('CR-G-260'), findsNothing);
    final heading = tester.getTopLeft(find.text('Teacher'));

    for (final from in [find.text('CR-G-103'), _cell(12, 0)]) {
      await tester.drag(from, const Offset(0, -200));
      await tester.pumpAndSettle();
      expect(
        tester.getCenter(find.text('CR-G-112')).dy,
        tester.getCenter(_cell(12, 0)).dy,
      );
    }
    expect(find.text('CR-G-101').hitTestable(), findsNothing);
    expect(tester.getTopLeft(find.text('Teacher')), heading);
    // The desktop adds its own scrollbars, which the grid's must not fight.
    expect(tester.takeException(), isNull);
  }, variant: TargetPlatformVariant.only(TargetPlatform.macOS));

  testWidgets('a long name is cut and a class short of weeks does not break '
      'the grid', (tester) async {
    await _pump(tester, _weeks(['Oct-2026']), [
      _class(1, _held(2), teacher: 'A very long teacher name ' * 5),
      _class(2, _held(9)),
    ]);

    expect(tester.takeException(), isNull);
    expect(_cell(1, 3), findsOneWidget);
    expect(
      find.descendant(of: _cell(1, 3), matching: find.byType(Icon)),
      findsNothing,
    );
    expect(_cell(2, 4), findsNothing);
  });

  testWidgets('larger text keeps the codes level with their rows', (
    tester,
  ) async {
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await _pump(tester, _weeks(['Oct-2026']), [
      _class(1, _held(4)),
      _class(2, _held(4)),
    ]);

    expect(tester.takeException(), isNull);
    expect(
      tester.getCenter(find.text('CR-G-102')).dy,
      tester.getCenter(_cell(2, 0)).dy,
    );
  });
}
