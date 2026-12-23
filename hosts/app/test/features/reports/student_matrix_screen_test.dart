import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/reports/models/student_matrix.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/student_matrix_screen.dart';
import 'package:the_strong_rope/features/reports/widgets/figure_link.dart';

import 'pushed_location.dart';

StudentMatrixRow _row(String name, {int? attendance = 90}) => StudentMatrixRow(
  token: '101',
  name: name,
  level: 'ABUZAR',
  className: 'A1',
  teacher: 'Tea Cher',
  attendance: attendance,
  mcqAttempted: 40,
  mcqScore: null,
  conduction: null,
  teaches: null,
);

StudentMatrix _report({int months = 12, List<StudentMatrixRow>? rows}) =>
    StudentMatrix(
      from: '2025-11-27',
      to: '2026-11-27',
      months: months,
      rows: rows ?? [_row('Ann Test'), _row('Bob Test', attendance: null)],
    );

Widget _wrap(
  Future<StudentMatrix> Function(int months) load, {
  ShareStudentMatrix? share,
}) => ProviderScope(
  key: UniqueKey(),
  overrides: [
    studentMatrixProvider.overrideWith((ref, months) => load(months)),
    if (share != null) shareStudentMatrixProvider.overrideWithValue(share),
  ],
  child: const MaterialApp(home: StudentMatrixScreen()),
);

/// The same screen on the web or a desktop app, in a 1920 by 1080 window.
Future<void> _pumpWide(WidgetTester tester, Widget screen) async {
  tester.view.physicalSize = const Size(1920, 1080);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [wideLayoutPlatformProvider.overrideWithValue(true)],
      child: screen,
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  // LAYOUT-R6
  testWidgets('a wide window stretches the table across the page', (
    tester,
  ) async {
    await _pumpWide(tester, _wrap((m) async => _report()));

    expect(tester.getSize(find.byType(DataTable)).width, greaterThan(1800));
  });

  testWidgets('a phone-width window leaves the table at its own width', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((m) async => _report()));
    await tester.pumpAndSettle();

    expect(tester.getSize(find.byType(DataTable)).width, lessThan(1800));
  });

  // TC-MATRIX-R1-01 and R3-01 (screen parts)
  testWidgets('opens on 12 months and states the period', (tester) async {
    final asked = <int>[];
    await tester.pumpWidget(
      _wrap((m) async {
        asked.add(m);
        return _report();
      }),
    );
    await tester.pumpAndSettle();

    expect(asked, [12]);
    expect(find.text('2025-11-27 to 2026-11-27'), findsOneWidget);
    final picker = tester.widget<SegmentedButton<int>>(
      find.byType(SegmentedButton<int>),
    );
    expect(picker.selected, {12});
    expect(find.text('Ann Test'), findsOneWidget);
    expect(find.text('Bob Test'), findsOneWidget);
  });

  testWidgets('choosing 3 months asks for 3', (tester) async {
    final asked = <int>[];
    await tester.pumpWidget(
      _wrap((m) async {
        asked.add(m);
        return _report(months: m);
      }),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.text('3 months'));
    await tester.pumpAndSettle();
    expect(asked, [12, 3]);
  });

  testWidgets('prints the colour legend', (tester) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();
    expect(find.text('Below 50%'), findsOneWidget);
    expect(find.text('50% to 79%'), findsOneWidget);
    expect(find.text('80% and above'), findsOneWidget);
  });

  // TC-MATRIX-R14-01 screen part
  testWidgets('says there are no classes to show when rows are empty', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report(rows: const [])));
    await tester.pumpAndSettle();
    expect(find.text('There are no classes to show.'), findsOneWidget);
    expect(find.byType(DataTable), findsNothing);
  });

  // TC-MATRIX-R15-01 screen part
  testWidgets('shows an error and no table when loading fails', (tester) async {
    await tester.pumpWidget(_wrap((_) async => throw Exception('boom')));
    await tester.pumpAndSettle();
    expect(find.text('The report could not be loaded.'), findsOneWidget);
    expect(find.text('Try again'), findsOneWidget);
    expect(find.byType(DataTable), findsNothing);
  });

  // TC-MATRIXDL-R1-01 screen part
  testWidgets('Share sends the period and format on screen', (tester) async {
    final shared = <(int, ReportFormat)>[];
    await tester.pumpWidget(
      _wrap(
        (m) async => _report(months: m),
        share: (months, format) async => shared.add((months, format)),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.text('6 months'));
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as Excel'));
    await tester.pumpAndSettle();

    expect(shared, [(6, ReportFormat.xlsx)]);
  });

  // TC-MATRIXDL-R2-01 screen part
  testWidgets('a failed download says so and leaves the report as it was', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (months, format) async => throw Exception('offline'),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as PDF'));
    await tester.pumpAndSettle();

    expect(
      find.text('The file could not be prepared. Please try again.'),
      findsOneWidget,
    );
    expect(find.text('Ann Test'), findsOneWidget);
  });

  testWidgets('there is nothing to share while the report is loading', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) => Completer<StudentMatrix>().future));
    await tester.pump();
    expect(find.byTooltip('Share'), findsNothing);
  });

  // TC-MATRIX-R38-01, R39-01, R40-01
  group('sort by', () {
    StudentMatrix sortable() => _report(
      rows: [
        _row('Name A', attendance: 60).copyScore(10),
        _row('Name B', attendance: 90).copyScore(null),
        _row('Name C', attendance: null).copyScore(80),
      ],
    );

    List<String> shown(WidgetTester tester) {
      final y = <String, double>{
        for (final n in ['Name A', 'Name B', 'Name C'])
          n: tester.getTopLeft(find.text(n)).dy,
      };
      return (y.keys.toList()..sort((a, b) => y[a]!.compareTo(y[b]!)));
    }

    Future<void> pick(WidgetTester tester, String label) async {
      await tester.tap(find.byType(DropdownButtonFormField<MatrixSort>));
      await tester.pumpAndSettle();
      await tester.tap(find.text(label).last);
      await tester.pumpAndSettle();
    }

    testWidgets('opens on Name, in the order the server sent', (tester) async {
      await tester.pumpWidget(_wrap((m) async => sortable()));
      await tester.pumpAndSettle();

      final box = tester.widget<DropdownButtonFormField<MatrixSort>>(
        find.byType(DropdownButtonFormField<MatrixSort>),
      );
      expect(box.initialValue, MatrixSort.name);
      expect(shown(tester), ['Name A', 'Name B', 'Name C']);
    });

    testWidgets('each choice reorders the rows, same rows, no new request', (
      tester,
    ) async {
      final asked = <int>[];
      await tester.pumpWidget(
        _wrap((m) async {
          asked.add(m);
          return sortable();
        }),
      );
      await tester.pumpAndSettle();

      await pick(tester, 'Attendance %');
      expect(shown(tester), ['Name B', 'Name A', 'Name C']);

      await pick(tester, 'MCQ score %');
      expect(shown(tester), ['Name C', 'Name A', 'Name B']);

      await pick(tester, 'Name');
      expect(shown(tester), ['Name A', 'Name B', 'Name C']);
      expect(asked, [12]);
    });
  });

  group('figures open their rows', () {
    StudentMatrixRow figures({
      int? classId = 12,
      int? attendance = 90,
      int? mcqAttempted = 40,
      int? mcqScore = 0,
      int? conduction = 75,
      bool conductionOpens = true,
    }) => StudentMatrixRow(
      token: '900101',
      name: 'Ann Test',
      level: 'ABUZAR',
      className: 'A1',
      classId: classId,
      teacher: 'Tea Cher',
      attendance: attendance,
      mcqAttempted: mcqAttempted,
      mcqScore: mcqScore,
      conduction: conduction,
      conductionOpens: conductionOpens,
      teaches: null,
    );

    Future<List<String>> pump(WidgetTester tester, StudentMatrixRow row) async {
      tester.view.physicalSize = const Size(2400, 1200);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final pushed = <String>[];
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            studentMatrixProvider.overrideWith(
              (ref, months) async => _report(rows: [row]),
            ),
          ],
          child: MaterialApp.router(
            routerConfig: reportRouter(const StudentMatrixScreen(), pushed),
          ),
        ),
      );
      await tester.pumpAndSettle();
      return pushed;
    }

    const link =
        '/admin/reports/student-matrix/900101/12'
        '?from=2025-11-27&to=2026-11-27&show=';

    // FIG-R5
    for (final (figure, show) in const [
      ('90%', 'present'),
      ('40%', 'answered'),
      ('0%', 'mcqs'),
      ('75%', 'held'),
    ]) {
      testWidgets('$figure opens show=$show', (tester) async {
        final pushed = await pump(tester, figures());

        await tester.tap(find.text(figure));
        await tester.pumpAndSettle();

        expect(pushed, ['$link$show']);
      });
    }

    Future<void> expectPlain(
      WidgetTester tester,
      StudentMatrixRow row,
      List<String> plain,
    ) async {
      final pushed = await pump(tester, row);
      for (final figure in plain) {
        await tester.tap(find.text(figure));
        await tester.pumpAndSettle();
      }
      expect(pushed, isEmpty);
    }

    // FIG-R2
    testWidgets('zero figures are plain', (tester) async {
      await pump(
        tester,
        figures(attendance: 0, mcqAttempted: 0, mcqScore: null, conduction: 0),
      );

      expect(find.byType(FigureLink), findsNWidgets(4));
      for (final cell in tester.widgetList<FigureLink>(
        find.byType(FigureLink),
      )) {
        expect(cell.onTap, isNull);
      }
    });

    // FIG-R7
    testWidgets('conduction out of reach is plain', (tester) async {
      await expectPlain(tester, figures(conductionOpens: false), ['75%']);
    });

    testWidgets('an older server gives no class id, so nothing opens', (
      tester,
    ) async {
      final older = StudentMatrixRow.fromJson({
        'token': '900101',
        'attendance': 90,
        'conduction': 75,
      });

      expect(older.classId, isNull);
      expect(older.conductionOpens, isFalse);
      await expectPlain(tester, older, ['90%', '75%']);
    });

    test('reads classId and conductionOpens', () {
      final r = StudentMatrixRow.fromJson({
        'classId': 12,
        'conductionOpens': true,
      });
      expect((r.classId, r.conductionOpens), (12, true));
    });
  });
}

extension on StudentMatrixRow {
  StudentMatrixRow copyScore(int? score) => StudentMatrixRow(
    token: token,
    name: name,
    level: level,
    className: className,
    classId: classId,
    teacher: teacher,
    attendance: attendance,
    mcqAttempted: mcqAttempted,
    mcqScore: score,
    conduction: conduction,
    conductionOpens: conductionOpens,
    teaches: teaches,
  );
}
