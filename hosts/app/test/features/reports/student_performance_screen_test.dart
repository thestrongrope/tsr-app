import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/reports/models/student_performance.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/student_performance_screen.dart';

import 'card_columns_expect.dart';
import 'pushed_location.dart';

class _FixedPermissions extends PermissionsNotifier {
  _FixedPermissions(List<String> permissions) {
    state = PermissionsState(
      payload: PermissionsPayload(
        version: 4,
        permissions: permissions,
        scopes: const PermissionScopes(gender: 1),
        issuedAt: '',
      ),
    );
  }
}

StudentPerformance _student(
  String token,
  String name,
  String level,
  String className, {
  int tsr = 60,
}) => StudentPerformance(
  token: token,
  name: name,
  level: level,
  className: className,
  sessions: 8,
  attendance: 83,
  totalMcqs: 4,
  mcqAttempted: 75,
  mcqPerformance: 50,
  recitation: 10,
  recitationAvg: 1.25,
  tsrScore: tsr,
);

StudentsReport _report({List<StudentPerformance>? students}) => StudentsReport(
  gender: 1,
  from: '2026-09-13',
  to: '2026-10-13',
  levels: const ['AMMAR', 'BILAL'],
  classes: const [
    StudentClass(className: 'A1', level: 'AMMAR'),
    StudentClass(className: 'B1', level: 'BILAL'),
    StudentClass(className: 'B2', level: 'BILAL'),
  ],
  students:
      students ??
      [
        _student('101', 'Ann Test', 'AMMAR', 'A1', tsr: 70),
        _student('202', 'Bob Test', 'BILAL', 'B1', tsr: 90),
        _student('303', 'Cy Test', 'BILAL', 'B2', tsr: 50),
      ],
);

Widget _wrap(
  Future<StudentsReport> Function(StudentsQuery) load, {
  List<String> permissions = const ['reports:read:gender'],
  ShareStudents? share,
  bool widePlatform = false,
}) {
  return ProviderScope(
    key: UniqueKey(),
    overrides: [
      wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      permissionsProvider.overrideWith((ref) => _FixedPermissions(permissions)),
      studentsReportProvider.overrideWith((ref, query) => load(query)),
      if (share != null) shareStudentsProvider.overrideWithValue(share),
    ],
    child: const MaterialApp(home: StudentPerformanceScreen()),
  );
}

/// The student names on screen, top to bottom.
List<String> _order(WidgetTester tester) {
  final names = ['Ann Test', 'Bob Test', 'Cy Test'];
  final found = [
    for (final n in names)
      if (find.text(n).evaluate().isNotEmpty) n,
  ];
  found.sort(
    (a, b) => tester
        .getTopLeft(find.text(a))
        .dy
        .compareTo(tester.getTopLeft(find.text(b)).dy),
  );
  return found;
}

void main() {
  testWidgets('shows each student with their figures, best TSR score first', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(800, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    expect(_order(tester), ['Bob Test', 'Ann Test', 'Cy Test']);
    expect(find.text('#101 · A1 · AMMAR'), findsOneWidget);
    expect(find.text('Attendance 83%'), findsNWidgets(3));
    expect(find.text('8 sessions'), findsNWidgets(3));
    expect(find.text('Recitation 10'), findsNWidgets(3));
    expect(find.text('1.25 per session'), findsNWidgets(3));
    expect(find.text('90%'), findsOneWidget);
  });

  testWidgets('opens on the last thirty days', (tester) async {
    final queries = <StudentsQuery>[];
    await tester.pumpWidget(
      _wrap((query) async {
        queries.add(query);
        return _report();
      }),
    );
    await tester.pumpAndSettle();

    final to = DateTime.now();
    final from = to.subtract(const Duration(days: 30));
    String d(DateTime x) =>
        '${x.year}-${x.month.toString().padLeft(2, '0')}-${x.day.toString().padLeft(2, '0')}';
    expect(queries.single.to, d(to));
    expect(queries.single.from, d(from));
    // Once loaded, the days shown are the ones the server answered with.
    expect(find.text('2026-09-13 to 2026-10-13'), findsOneWidget);
  });

  testWidgets('TC-PERF-R1-03 the period from 1 November 2021 to today is asked '
      'for and shows its students', (tester) async {
    tester.view.physicalSize = const Size(800, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final queries = <StudentsQuery>[];
    await tester.pumpWidget(
      _wrap((query) async {
        queries.add(query);
        return _report();
      }),
    );
    await tester.pumpAndSettle();
    final today = DateTime.now();

    await tester.tap(find.byIcon(Icons.date_range));
    await tester.pumpAndSettle();
    await tester.tap(find.byTooltip('Switch to input'));
    await tester.pumpAndSettle();
    final fields = find.descendant(
      of: find.byType(DateRangePickerDialog),
      matching: find.byType(TextField),
    );
    await tester.enterText(fields.first, '11/01/2021');
    await tester.enterText(
      fields.last,
      '${today.month}/${today.day}/${today.year}',
    );
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    String two(int n) => n.toString().padLeft(2, '0');
    expect(find.byType(DateRangePickerDialog), findsNothing);
    expect(queries.last.from, '2021-11-01');
    expect(
      queries.last.to,
      '${today.year}-${two(today.month)}-${two(today.day)}',
    );
    expect(_order(tester), ['Bob Test', 'Ann Test', 'Cy Test']);
  });

  testWidgets('a level chip then a class narrows the students', (tester) async {
    tester.view.physicalSize = const Size(800, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    var requests = 0;
    await tester.pumpWidget(
      _wrap((_) async {
        requests++;
        return _report();
      }),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
    await tester.pumpAndSettle();
    expect(_order(tester), ['Bob Test', 'Cy Test']);

    await tester.tap(find.byType(DropdownButtonFormField<String?>));
    await tester.pumpAndSettle();
    await tester.tap(find.text('B2').last);
    await tester.pumpAndSettle();
    expect(_order(tester), ['Cy Test']);
    expect(requests, 1, reason: 'filtering does not ask the server again');
  });

  testWidgets('search matches token, name or class', (tester) async {
    tester.view.physicalSize = const Size(800, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), '202');
    await tester.pumpAndSettle();
    expect(_order(tester), ['Bob Test']);

    await tester.enterText(find.byType(TextField), 'cy');
    await tester.pumpAndSettle();
    expect(_order(tester), ['Cy Test']);

    await tester.enterText(find.byType(TextField), 'a1');
    await tester.pumpAndSettle();
    expect(_order(tester), ['Ann Test']);

    await tester.enterText(find.byType(TextField), 'nobody');
    await tester.pumpAndSettle();
    expect(find.text('No students match your search.'), findsOneWidget);
  });

  testWidgets('Order by changes the order', (tester) async {
    tester.view.physicalSize = const Size(800, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    await tester.tap(find.byType(DropdownButtonFormField<StudentSort>));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Name').last);
    await tester.pumpAndSettle();

    expect(_order(tester), ['Ann Test', 'Bob Test', 'Cy Test']);
  });

  testWidgets('Class and Order by fit side by side on a phone', (tester) async {
    // An iPhone 17 is 402 wide. A dropdown takes the width of its longest
    // choice unless told to fill its half of the row.
    tester.view.physicalSize = const Size(402, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
  });

  testWidgets('a period with no students says so', (tester) async {
    await tester.pumpWidget(_wrap((_) async => _report(students: [])));
    await tester.pumpAndSettle();

    expect(find.text('No students were found in this period.'), findsOneWidget);
  });

  testWidgets('a period the server refuses says why', (tester) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => throw const ApiException(
          'The range can cover at most 10 years',
          422,
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('The range can cover at most 10 years'), findsOneWidget);
    expect(find.text('The report could not be loaded.'), findsNothing);
  });

  testWidgets('a failure offers Try again, which asks again', (tester) async {
    var requests = 0;
    await tester.pumpWidget(
      _wrap((_) async {
        requests++;
        if (requests == 1) throw Exception('offline');
        return _report();
      }),
    );
    await tester.pumpAndSettle();

    expect(find.text('The report could not be loaded.'), findsOneWidget);
    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();

    expect(find.text('Bob Test'), findsOneWidget);
    expect(requests, 2);
  });

  testWidgets('only someone who reaches every class chooses the gender', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();
    expect(find.text('Ladies'), findsNothing);

    await tester.pumpWidget(
      _wrap((_) async => _report(), permissions: ['reports:read:all']),
    );
    await tester.pumpAndSettle();
    expect(find.text('Ladies'), findsOneWidget);
  });

  testWidgets('Share sends the dates, level and class on screen', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(800, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final shared = <(StudentsQuery, String?, String?, ReportFormat)>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (query, level, className, format) async =>
            shared.add((query, level, className, format)),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(DropdownButtonFormField<String?>));
    await tester.pumpAndSettle();
    await tester.tap(find.text('B2').last);
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as Excel'));
    await tester.pumpAndSettle();

    expect(shared, hasLength(1));
    final (query, level, className, format) = shared.single;
    expect(query.gender, 1);
    expect(query.from, isNotNull);
    expect(level, 'BILAL');
    expect(className, 'B2');
    expect(format, ReportFormat.xlsx);
  });

  testWidgets('a failed download says so and leaves the report as it was', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (query, level, className, format) async =>
            throw Exception('offline'),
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
    expect(find.text('Bob Test'), findsOneWidget);
    final menu = tester.widget<PopupMenuButton<ReportFormat>>(
      find.byType(PopupMenuButton<ReportFormat>),
    );
    expect(menu.enabled, isTrue);
  });

  testWidgets('there is nothing to share while the report is loading', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) => Completer<StudentsReport>().future));
    await tester.pump();

    expect(find.byTooltip('Share'), findsNothing);
  });

  group('on a wide window', () {
    // Best TSR score first: Bob, then Ann.
    final first = find.text('Bob Test');
    final second = find.text('Ann Test');

    testWidgets('the students sit side by side', (tester) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(
        _wrap((_) async => _report(), widePlatform: true),
      );
      await tester.pumpAndSettle();

      expectSideBySide(tester, first, second);
    });

    testWidgets('a tablet keeps the students in one column', (tester) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(_wrap((_) async => _report()));
      await tester.pumpAndSettle();

      expectStacked(tester, first, second);
    });
  });

  group('figures open their rows', () {
    StudentPerformance figures({
      int? classId = 12,
      int sessions = 8,
      int attendance = 83,
      int totalMcqs = 4,
      int mcqAttempted = 75,
      int recitation = 10,
      bool recitationOpens = true,
    }) => StudentPerformance(
      token: '900101',
      name: 'Ann Test',
      level: 'AMMAR',
      className: 'A1',
      classId: classId,
      sessions: sessions,
      attendance: attendance,
      totalMcqs: totalMcqs,
      mcqAttempted: mcqAttempted,
      mcqPerformance: 0,
      recitation: recitation,
      recitationAvg: 1.25,
      recitationOpens: recitationOpens,
      tsrScore: 61,
    );

    Future<List<String>> pump(
      WidgetTester tester,
      StudentPerformance student,
    ) async {
      tester.view.physicalSize = const Size(800, 3000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final pushed = <String>[];
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            permissionsProvider.overrideWith(
              (ref) => _FixedPermissions(const ['reports:read:gender']),
            ),
            // The report answers its own days and gender, not the asked ones.
            studentsReportProvider.overrideWith(
              (ref, query) async => _report(students: [student]),
            ),
          ],
          child: MaterialApp.router(
            routerConfig: reportRouter(
              const StudentPerformanceScreen(),
              pushed,
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      return pushed;
    }

    const link =
        '/admin/reports/students/900101/12'
        '?from=2026-09-13&to=2026-10-13&gender=1&show=';

    // FIG-R5
    for (final (figure, show) in const [
      ('Attendance 83%', 'present'),
      ('8 sessions', 'sessions'),
      ('MCQs 75% attempted', 'answered'),
      ('of 4', 'mcqs'),
      ('0% correct', 'mcqs'),
      ('Recitation 10', 'recitation'),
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
      StudentPerformance student,
      List<String> plain,
    ) async {
      final pushed = await pump(tester, student);
      for (final figure in plain) {
        await tester.tap(find.text(figure));
        await tester.pumpAndSettle();
      }
      expect(pushed, isEmpty);
    }

    // FIG-R2
    testWidgets('figures with no rows, TSR score and per session are plain', (
      tester,
    ) async {
      await expectPlain(
        tester,
        figures(
          sessions: 0,
          attendance: 0,
          totalMcqs: 0,
          mcqAttempted: 0,
          recitation: 0,
        ),
        [
          'Attendance 0%',
          '0 sessions',
          'MCQs 0% attempted',
          'of 0',
          '0% correct',
          'Recitation 0',
          '1.25 per session',
          '61%',
        ],
      );
    });

    // TC-FIG-R21-01
    testWidgets('the name opens the sessions of the report\'s days', (
      tester,
    ) async {
      final pushed = await pump(tester, figures(sessions: 0, attendance: 0));

      await tester.tap(find.text('Ann Test'));
      await tester.pumpAndSettle();

      expect(pushed, ['${link}sessions']);
    });

    // FIG-R7
    testWidgets('recitation out of reach is plain', (tester) async {
      await expectPlain(tester, figures(recitationOpens: false), [
        'Recitation 10',
      ]);
    });

    testWidgets('an older server gives no class id, so nothing opens', (
      tester,
    ) async {
      final older = StudentPerformance.fromJson({
        'token': '900101',
        'name': 'Ann Test',
        'sessions': 8,
        'attendance': 83,
        'totalMcqs': 4,
        'mcqAttempted': 75,
        'recitation': 10,
      });

      expect(older.classId, isNull);
      expect(older.recitationOpens, isFalse);
      await expectPlain(tester, older, [
        'Ann Test',
        'Attendance 83%',
        '8 sessions',
        'MCQs 75% attempted',
        'of 4',
        'Recitation 10',
      ]);
    });

    test('reads classId and recitationOpens', () {
      final s = StudentPerformance.fromJson({
        'classId': 12,
        'recitationOpens': true,
      });
      expect((s.classId, s.recitationOpens), (12, true));
    });
  });
}
