import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/classes/models/models.dart'
    show ConductionEditData, ConductionSession, ConductionStudent;
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/reports/models/conduction_report.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/conduction_report_screen.dart';
import 'package:the_strong_rope/features/reports/widgets/figure_link.dart';

/// Issue 416: the Conduction report's figures open the rows they count.
class _FixedPermissions extends PermissionsNotifier {
  _FixedPermissions() {
    state = PermissionsState(
      payload: const PermissionsPayload(
        version: 4,
        permissions: ['reports:read:gender'],
        scopes: PermissionScopes(gender: 1),
        issuedAt: '',
      ),
    );
  }
}

const _figures = [
  'Conduction 60%',
  'Attendance 50%',
  'Conducted 3',
  'of 7',
  '2 not filled',
  '2 not conducted',
];

ConductionClass _class({
  int expected = 7,
  int conducted = 3,
  int notFilled = 2,
  int notConducted = 2,
  int percentConduction = 60,
  int percentAttendance = 50,
}) => ConductionClass(
  level: 'AMMAR',
  className: 'A1',
  teacher: 'Teacher A1',
  expected: expected,
  conducted: conducted,
  notFilled: notFilled,
  notConducted: notConducted,
  students: 20,
  percentConduction: percentConduction,
  percentAttendance: percentAttendance,
  percentNotFilled: 29,
);

ConductionWeekRow _row(
  int day,
  WeekStatus status, {
  int classId = 7,
  String className = 'A1',
  int? attendance,
  int? attendanceSessionId,
}) => ConductionWeekRow(
  classId: classId,
  level: 'AMMAR',
  className: className,
  teacher: 'Teacher $className',
  status: status,
  conductedOn: status == WeekStatus.notFilled ? null : '2026-09-$day',
  reason: status == WeekStatus.notHeld ? 'Rain' : null,
  attendance: attendance,
  from: '2026-09-$day',
  to: '2026-09-${day + 6}',
  attendanceSessionId: attendanceSessionId,
);

/// Seven rows of class code A1 (two classes share it, one week has two
/// sessions) and one of another class.
final _rows = [
  _row(10, WeekStatus.held, attendance: 12),
  _row(11, WeekStatus.held, attendance: 10),
  _row(12, WeekStatus.held, classId: 9, attendance: 8),
  _row(13, WeekStatus.notHeld),
  _row(14, WeekStatus.notHeld),
  _row(15, WeekStatus.notFilled),
  _row(16, WeekStatus.notFilled),
  _row(17, WeekStatus.held, classId: 8, className: 'B1', attendance: 4),
];

ConductionReport _report({
  ConductionClass? summary,
  List<ConductionWeekRow>? rows,
  int? attendance = 2,
  int? attendanceSessionId = 91,
  String weekOf = '04-Oct to 10-Oct',
}) => ConductionReport(
  gender: 1,
  year: 2026,
  week: 40,
  weekOf: weekOf,
  summaryStart: 'Sun, 30-Aug-26',
  summaryEnd: 'Sat, 10-Oct-26',
  periodFrom: '2026-08-30',
  periodTo: '2026-10-10',
  levels: const ['AMMAR'],
  classes: [summary ?? _class()],
  lastWeek: [
    ConductionWeekRow(
      classId: 7,
      level: 'AMMAR',
      className: 'A1',
      teacher: 'Teacher A1',
      status: WeekStatus.held,
      conductedOn: '2026-10-08',
      attendance: attendance,
      duration: 60,
      attendanceSessionId: attendanceSessionId,
    ),
  ],
  rows: rows ?? _rows,
);

ConductionEditData _session() => ConductionEditData(
  session: ConductionSession(
    id: 91,
    conductedOn: DateTime(2026, 10, 8),
    conducted: true,
    duration: 60,
    attendance: 2,
    arabicConducted: true,
    arabicTopic: 'Letters',
    sessionKind: 'Online',
    quranRecitationSurah: 2,
    editable: true,
  ),
  attendance: const [
    ConductionStudent(token: 900001, name: 'Student One', present: true),
    ConductionStudent(token: 900002, name: 'Student Two', present: true),
    ConductionStudent(token: 900003, name: 'Student Three'),
  ],
);

Future<void> _pump(
  WidgetTester tester,
  ConductionReport report, {
  Size size = const Size(800, 2400),
  double textScale = 1,
  bool sessionFails = false,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        permissionsProvider.overrideWith((ref) => _FixedPermissions()),
        conductionReportProvider.overrideWith((ref, query) async => report),
        conductionSessionProvider((classId: 7, sessionId: 91)).overrideWith(
          (ref) async => sessionFails ? throw Exception('offline') : _session(),
        ),
      ],
      child: const MaterialApp(home: ConductionReportScreen()),
    ),
  );
  await tester.pumpAndSettle();
}

final _sheet = find.byKey(const ValueKey('conduction-rows-sheet'));

Finder _inSheet(Finder matching) =>
    find.descendant(of: _sheet, matching: matching);

Finder get _sheetRows => _inSheet(find.byType(ListTile));

bool _isLink(WidgetTester tester, String text) =>
    tester.widget<FigureLink>(find.widgetWithText(FigureLink, text)).onTap !=
    null;

Future<void> _open(WidgetTester tester, String figure) async {
  await tester.ensureVisible(find.text(figure));
  await tester.pumpAndSettle();
  await tester.tap(find.text(figure));
  await tester.pumpAndSettle();
}

String _selectedChip(WidgetTester tester) {
  final chip = tester
      .widgetList<ChoiceChip>(_inSheet(find.byType(ChoiceChip)))
      .singleWhere((c) => c.selected);
  return (chip.label as Text).data!;
}

void main() {
  for (final (figure, chip, count) in const [
    ('Conduction 60%', 'Conducted 3', 3),
    ('Attendance 50%', 'Conducted 3', 3),
    ('Conducted 3', 'Conducted 3', 3),
    ('of 7', 'All 7', 7),
    ('2 not filled', 'Not filled 2', 2),
    ('2 not conducted', 'Not conducted 2', 2),
  ]) {
    testWidgets('"$figure" opens the rows it counts', (tester) async {
      await _pump(tester, _report());

      await _open(tester, figure);

      expect(_selectedChip(tester), chip);
      expect(_sheetRows, findsNWidgets(count));
      expect(_inSheet(find.text('A1 · AMMAR')), findsOneWidget);
      expect(
        _inSheet(find.text('Overall, 2026-08-30 to 2026-10-10')),
        findsOneWidget,
      );
    });
  }

  testWidgets('each chip states its count and shows those rows', (
    tester,
  ) async {
    await _pump(tester, _report());
    await _open(tester, 'of 7');

    expect(
      _inSheet(find.textContaining('present of 20 students')),
      findsNWidgets(3),
    );
    expect(
      _inSheet(find.text('Conducted · 12 present of 20 students')),
      findsOneWidget,
    );
    expect(_inSheet(find.text('Not conducted · Rain')), findsNWidgets(2));
    expect(_inSheet(find.text('2026-09-15 to 2026-09-21')), findsOneWidget);

    for (final (chip, count) in const [
      ('Conducted 3', 3),
      ('Not conducted 2', 2),
      ('Not filled 2', 2),
      ('All 7', 7),
    ]) {
      await tester.tap(find.widgetWithText(ChoiceChip, chip));
      await tester.pumpAndSettle();

      expect(_sheetRows, findsNWidgets(count), reason: chip);
    }
  });

  testWidgets('zero figures are plain text', (tester) async {
    await _pump(
      tester,
      _report(
        summary: _class(
          expected: 2,
          conducted: 0,
          notFilled: 2,
          notConducted: 0,
          percentConduction: 0,
          percentAttendance: 0,
        ),
        rows: [_row(15, WeekStatus.notFilled), _row(16, WeekStatus.notFilled)],
        attendance: 0,
      ),
    );

    for (final figure in const [
      'Conduction 0%',
      'Attendance 0%',
      'Conducted 0',
      '0 not conducted',
      '0 present',
    ]) {
      expect(_isLink(tester, figure), isFalse, reason: figure);
    }
    expect(_isLink(tester, 'of 2'), isTrue);
    expect(_isLink(tester, '2 not filled'), isTrue);
  });

  testWidgets('an old server sends no rows, so every figure is plain', (
    tester,
  ) async {
    await _pump(tester, _report(rows: const [], attendanceSessionId: null));

    for (final figure in [..._figures, '2 present']) {
      expect(_isLink(tester, figure), isFalse, reason: figure);
    }
  });

  testWidgets('"N present" opens that session on Present', (tester) async {
    await _pump(tester, _report());

    await _open(tester, '2 present');

    expect(find.text('Class Conducted'), findsOneWidget);
    expect(find.text('Present'), findsNWidgets(2));
    expect(find.text('Absent'), findsNothing);
    expect(find.text('Student Three'), findsNothing);
    // The session's own details come with its names.
    expect(find.text('Letters'), findsOneWidget);
    expect(find.text('Online'), findsOneWidget);
    // The report only shows rows; a session is edited from the class's list.
    expect(find.text('Edit'), findsNothing);
  });

  // The server may name the session on the window rows only.
  ConductionWeekRow windowRow(int sessionId) => ConductionWeekRow(
    classId: 7,
    level: 'AMMAR',
    className: 'A1',
    teacher: 'Teacher A1',
    status: WeekStatus.held,
    conductedOn: '2026-10-08',
    attendance: 2,
    duration: 60,
    attendanceSessionId: sessionId,
  );

  testWidgets('"N present" takes the session from the same window row', (
    tester,
  ) async {
    await _pump(
      tester,
      _report(attendanceSessionId: null, rows: [..._rows, windowRow(91)]),
    );

    await _open(tester, '2 present');

    expect(find.text('Class Conducted'), findsOneWidget);
  });

  testWidgets('"N present" is plain when two window rows could be the one', (
    tester,
  ) async {
    await _pump(
      tester,
      _report(attendanceSessionId: null, rows: [windowRow(91), windowRow(92)]),
    );

    expect(_isLink(tester, '2 present'), isFalse);
  });

  testWidgets('"N present" is plain without a session to open', (tester) async {
    await _pump(tester, _report(attendanceSessionId: null));

    expect(_isLink(tester, '2 present'), isFalse);
  });

  testWidgets('a session that cannot be loaded says so', (tester) async {
    await _pump(tester, _report(), sessionFails: true);

    await _open(tester, '2 present');

    expect(find.text('The session could not be loaded.'), findsOneWidget);
    expect(find.text('Try again'), findsOneWidget);
  });

  testWidgets('the week heading states the week and its days', (tester) async {
    await _pump(tester, _report());

    expect(find.text('Week 40, 04-Oct to 10-Oct'), findsOneWidget);
    expect(find.text('This week'), findsNothing);
  });

  testWidgets('a week with no days is headed by its number', (tester) async {
    await _pump(tester, _report(weekOf: ''));

    expect(find.text('Week 40'), findsNWidgets(2));
  });

  group('large text on a phone', () {
    const phone = Size(360, 800);

    testWidgets('the report and a class sheet do not overflow', (tester) async {
      await _pump(tester, _report(), size: phone, textScale: 2);
      expect(tester.takeException(), isNull);

      await tester.scrollUntilVisible(
        find.text('of 7'),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await _open(tester, 'of 7');

      expect(_sheet, findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    for (final scale in const [1.3, 2.0]) {
      testWidgets('the session sheet does not overflow at $scale', (
        tester,
      ) async {
        await _pump(tester, _report(), size: phone, textScale: scale);

        await tester.scrollUntilVisible(
          find.text('2 present'),
          200,
          scrollable: find.byType(Scrollable).first,
        );
        await _open(tester, '2 present');
        expect(find.text('Class Conducted'), findsOneWidget);
        expect(tester.takeException(), isNull);

        await tester.scrollUntilVisible(
          find.text('Student Two'),
          200,
          scrollable: find
              .descendant(
                of: find.byType(DraggableScrollableSheet),
                matching: find.byType(Scrollable),
              )
              .first,
        );

        expect(tester.takeException(), isNull);
      });
    }
  });
}
