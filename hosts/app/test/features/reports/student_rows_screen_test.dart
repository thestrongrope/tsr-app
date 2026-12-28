import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/reports/models/student_rows.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/student_rows_screen.dart';

import 'card_columns_expect.dart';

Map<String, dynamic> _json({
  String from = '2026-11-01',
  String to = '2026-11-30',
  String? countedFrom,
  bool recited = true,
  bool taught = false,
  String firstDate = '2026-11-03',
}) => {
  'token': '900101',
  'name': 'Ann Test',
  'classId': 12,
  'class': 'A1',
  'level': 'AMMAR',
  'from': from,
  'to': to,
  'countedFrom': countedFrom ?? from,
  'summary': {'sessions': 3, 'present': 2, 'attendance': 67},
  'sessions': [
    {'date': firstDate, 'present': true, 'recitation': 2},
    {'date': '2026-11-10', 'present': false, 'recitation': 0},
    {'date': '2026-11-17', 'present': true, 'recitation': 0},
  ],
  'mcqs': [
    {
      'quizId': 1,
      'name': 'Week one',
      'topic': 'Purity',
      'publishedOn': '2026-11-04',
      'answered': true,
      'correct': 3,
      'questions': 5,
    },
    {
      'quizId': 2,
      'name': 'Week two',
      'topic': 'Prayer',
      'publishedOn': '2026-11-11',
      'answered': false,
      'correct': 0,
      'questions': 4,
    },
  ],
  'recited': recited
      ? [
          {'date': '2026-11-03', 'class': 'B7', 'recitation': 2},
        ]
      : null,
  'taught': taught
      ? [
          {'date': '2026-11-05', 'class': 'C1', 'held': true, 'reason': null},
          {'date': '2026-11-12', 'class': 'C2', 'held': false, 'reason': 'Ill'},
        ]
      : null,
};

StudentRows _rows({
  bool taught = false,
  bool recited = true,
  String? countedFrom,
}) => StudentRows.fromJson(
  _json(taught: taught, recited: recited, countedFrom: countedFrom),
);

const _path = '/admin/reports/students/900101/12';
const _period = 'from=2026-11-01&to=2026-11-30';

Future<GoRouter> _pump(
  WidgetTester tester,
  Future<StudentRows> Function(StudentRowsQuery) load, {
  String location = '$_path?$_period&gender=2',
  bool wide = false,
}) async {
  tester.view.physicalSize = const Size(800, 3000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final router = GoRouter(
    initialLocation: location,
    routes: [
      GoRoute(
        path: '/admin/reports/students/:token/:classId',
        builder: (_, state) =>
            StudentRowsScreen.fromRoute(StudentRowsSource.performance, state),
      ),
      GoRoute(
        path: '/admin/reports/student-matrix/:token/:classId',
        builder: (_, state) =>
            StudentRowsScreen.fromRoute(StudentRowsSource.matrix, state),
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(wide),
        studentRowsProvider.overrideWith((ref, query) => load(query)),
      ],
      child: MaterialApp.router(routerConfig: router),
    ),
  );
  await tester.pumpAndSettle();
  return router;
}

String _location(GoRouter router) =>
    router.routerDelegate.currentConfiguration.uri.toString();

Future<void> _tapText(WidgetTester tester, String text) async {
  await tester.tap(find.text(text));
  await tester.pumpAndSettle();
}

void main() {
  group('model', () {
    test('a null list is not available, an empty one is none', () {
      final rows = StudentRows.fromJson(_json(recited: false));
      expect(rows.recited, isNull);
      expect(rows.taught, isNull);
      expect(StudentRows.fromJson(_json()).recited, hasLength(1));
    });

    test('a body that is not the rows throws', () {
      expect(() => StudentRows.fromJson('oops'), throwsFormatException);
      expect(
        () => StudentRows.fromJson(<String, dynamic>{'sessions': []}),
        throwsFormatException,
      );
    });
  });

  testWidgets('asks with the class, period and gender of the address', (
    tester,
  ) async {
    final asked = <StudentRowsQuery>[];
    await _pump(tester, (query) async {
      asked.add(query);
      return _rows();
    });

    expect(asked, [
      (
        source: StudentRowsSource.performance,
        token: '900101',
        classId: 12,
        gender: 2,
        from: '2026-11-01',
        to: '2026-11-30',
        own: false,
      ),
    ]);
  });

  testWidgets(
    'students=own in the address is asked for and survives a filter',
    (tester) async {
      final asked = <StudentRowsQuery>[];
      final router = await _pump(tester, (query) async {
        asked.add(query);
        return _rows();
      }, location: '/admin/reports/student-matrix/900101/12?students=own');

      await _tapText(tester, 'Present 2');

      expect(asked.map((q) => q.own), everyElement(isTrue));
      expect(_location(router), contains('students=own'));
    },
  );

  // FIG-R3, G3
  testWidgets('states the days the server counted, not the address\'s', (
    tester,
  ) async {
    await _pump(
      tester,
      (_) async =>
          StudentRows.fromJson(_json(from: '2026-10-25', to: '2026-12-05')),
    );

    expect(find.text('2026-10-25 to 2026-12-05'), findsOneWidget);
    expect(find.text('Ann Test'), findsOneWidget);
    expect(find.text('#900101 · A1 · AMMAR'), findsOneWidget);
    expect(find.textContaining('Counted from'), findsNothing);
  });

  // Only the class's sessions and MCQs are counted from the joining day;
  // recitation and sessions taught cover any class over the whole period.
  for (final (show, stated) in [
    ('sessions', true),
    ('mcqs', true),
    ('recitation', false),
    ('taught', false),
  ]) {
    testWidgets('the later joining day on $show: ${stated ? '' : 'not '}'
        'stated', (tester) async {
      await _pump(
        tester,
        (_) async => _rows(countedFrom: '2026-11-09', taught: true),
        location: '$_path?$_period&show=$show',
      );

      expect(
        find.text('Counted from 2026-11-09, when the student joined the class'),
        stated ? findsOneWidget : findsNothing,
      );
    });
  }

  testWidgets('opens on all sessions, with counts on the chips', (
    tester,
  ) async {
    await _pump(tester, (_) async => _rows());

    expect(find.text('Present 2'), findsOneWidget);
    expect(find.text('Absent 1'), findsOneWidget);
    expect(find.text('All 3'), findsOneWidget);
    expect(find.text('2026-11-03'), findsOneWidget);
    expect(find.text('2026-11-10'), findsOneWidget);
    expect(find.text('2026-11-17'), findsOneWidget);
  });

  testWidgets('a chip filters in memory and is kept in the address', (
    tester,
  ) async {
    var asked = 0;
    final router = await _pump(tester, (_) async {
      asked++;
      return _rows();
    });

    await _tapText(tester, 'Absent 1');

    expect(find.text('2026-11-10'), findsOneWidget);
    expect(find.text('2026-11-03'), findsNothing);
    expect(_location(router), '$_path?$_period&gender=2&show=absent');
    expect(asked, 1);
  });

  testWidgets('show=present opens on the present rows', (tester) async {
    await _pump(
      tester,
      (_) async => _rows(),
      location: '$_path?$_period&show=present',
    );

    expect(find.text('2026-11-03'), findsOneWidget);
    expect(find.text('2026-11-10'), findsNothing);
  });

  testWidgets('MCQs show correct of questions, answered or all', (
    tester,
  ) async {
    await _pump(
      tester,
      (_) async => _rows(),
      location: '$_path?$_period&show=answered',
    );

    expect(find.text('Week one'), findsOneWidget);
    expect(find.text('3 of 5 correct'), findsOneWidget);
    expect(find.text('Week two'), findsNothing);
    expect(find.text('Answered 1'), findsOneWidget);
    expect(find.text('Not answered 1'), findsOneWidget);

    await _tapText(tester, 'All 2');

    expect(find.text('0 of 4 correct · Not answered'), findsOneWidget);
  });

  testWidgets('recitation lists each mark with its class', (tester) async {
    await _pump(tester, (_) async => _rows());

    await _tapText(tester, 'Recitation');

    expect(find.text('B7 · Recitation 2'), findsOneWidget);
  });

  // FIG-R7
  testWidgets('a list the server withheld has no chip and is not shown', (
    tester,
  ) async {
    await _pump(
      tester,
      (_) async => _rows(recited: false),
      location: '$_path?$_period&show=recitation',
    );

    expect(find.text('Recitation'), findsNothing);
    expect(find.text('Sessions taught'), findsNothing);
    expect(find.text('All 3'), findsOneWidget);
  });

  testWidgets('sessions taught: held first, then those not conducted', (
    tester,
  ) async {
    final asked = <StudentRowsQuery>[];
    await _pump(tester, (query) async {
      asked.add(query);
      return _rows(taught: true, recited: false);
    }, location: '/admin/reports/student-matrix/900101/12?$_period&show=held');

    expect(asked.single.source, StudentRowsSource.matrix);
    expect(asked.single.gender, isNull);
    expect(find.text('C1'), findsOneWidget);
    expect(find.text('C2 · Not conducted: Ill'), findsNothing);

    await _tapText(tester, 'Not conducted 1');

    expect(find.text('C2 · Not conducted: Ill'), findsOneWidget);
    expect(find.text('C1'), findsNothing);
  });

  testWidgets('an unknown filter and no period fall back safely', (
    tester,
  ) async {
    final asked = <StudentRowsQuery>[];
    await _pump(tester, (query) async {
      asked.add(query);
      return _rows();
    }, location: '/admin/reports/students/900101/nope?show=zzz');

    expect(asked.single.from, isNull);
    expect(asked.single.to, isNull);
    expect(asked.single.classId, 0);
    expect(find.text('All 3'), findsOneWidget);
  });

  testWidgets('says so when a filter has no rows', (tester) async {
    await _pump(
      tester,
      (_) async => StudentRows.fromJson(_json()..['sessions'] = <dynamic>[]),
    );

    expect(find.text('Nothing to show for this period.'), findsOneWidget);
  });

  // FIG-R4
  testWidgets('a new date range sends a new request and changes the rows', (
    tester,
  ) async {
    final asked = <StudentRowsQuery>[];
    final router = await _pump(tester, (query) async {
      asked.add(query);
      final from = query.from!;
      return StudentRows.fromJson(
        _json(from: from, to: query.to!, firstDate: from),
      );
    }, location: '$_path?$_period&gender=2&show=present');

    await tester.tap(find.text('2026-11-01 to 2026-11-30'));
    await tester.pumpAndSettle();
    await tester.tap(find.byTooltip('Switch to input'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField).first, '10/05/2026');
    await tester.enterText(find.byType(TextField).last, '10/20/2026');
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    expect(asked.map((q) => (q.from, q.to)), [
      ('2026-11-01', '2026-11-30'),
      ('2026-10-05', '2026-10-20'),
    ]);
    expect(asked.last.gender, 2);
    expect(find.text('2026-10-05 to 2026-10-20'), findsOneWidget);
    expect(find.text('2026-10-05'), findsOneWidget);
    expect(
      _location(router),
      '$_path?from=2026-10-05&to=2026-10-20&gender=2&show=present',
    );
  });

  testWidgets('the date picker opens on days outside today\'s range', (
    tester,
  ) async {
    await _pump(
      tester,
      (_) async => throw const ApiException('Choose a shorter period', 422),
      location: '$_path?from=2019-01-01&to=2099-01-01',
    );

    await tester.tap(find.text('2019-01-01 to 2099-01-01'));
    await tester.pumpAndSettle();

    expect(tester.takeException(), isNull);
    expect(find.byType(DateRangePickerDialog), findsOneWidget);
  });

  testWidgets('a refusal shows the server\'s words and keeps the dates', (
    tester,
  ) async {
    await _pump(
      tester,
      (_) async => throw const ApiException('Choose a shorter period', 422),
    );

    expect(find.text('Choose a shorter period'), findsOneWidget);
    expect(find.text('2026-11-01 to 2026-11-30'), findsOneWidget);
    expect(find.text('Try again'), findsOneWidget);
  });

  testWidgets('any other failure offers a retry', (tester) async {
    var asked = 0;
    await _pump(tester, (_) async {
      asked++;
      if (asked == 1) throw const ApiException('boom', 500);
      return _rows();
    });

    expect(find.text('The rows could not be loaded.'), findsOneWidget);
    await _tapText(tester, 'Try again');
    expect(find.text('Ann Test'), findsOneWidget);
  });

  testWidgets('a wide window puts the rows in columns', (tester) async {
    await _pump(tester, (_) async => _rows(), wide: true);
    useDesktopWindow(tester);
    await tester.pumpAndSettle();

    expectSideBySide(tester, find.text('2026-11-03'), find.text('2026-11-10'));
  });

  testWidgets('TC-PERF-R2-02 600 sessions open and the last can be reached', (
    tester,
  ) async {
    String day(int i) =>
        DateTime.utc(2022, 1, 1 + i).toIso8601String().substring(0, 10);
    await _pump(
      tester,
      (_) async => StudentRows.fromJson(
        _json()
          ..['sessions'] = [
            for (var i = 0; i < 600; i++)
              {'date': day(i), 'present': true, 'recitation': 0},
          ],
      ),
    );

    expect(tester.takeException(), isNull);
    expect(find.text('All 600'), findsOneWidget);
    final last = find.text(day(599));
    await tester.ensureVisible(last);
    await tester.pumpAndSettle();
    expect(last.hitTestable(), findsOneWidget);
  });

  // The pages are children of their report, reached by a tap or by a reload.
  for (final pushed in [true, false]) {
    testWidgets(
      '${pushed ? 'pushed' : 'reloaded'}: a chip keeps one page, and back '
      'is the report',
      (tester) async {
        final router = GoRouter(
          initialLocation: pushed
              ? '/admin/reports/students'
              : '$_path?$_period',
          routes: [
            GoRoute(
              path: '/admin/reports/students',
              builder: (_, _) => const Scaffold(body: Text('the report')),
              routes: [
                GoRoute(
                  path: ':token/:classId',
                  builder: (_, state) => StudentRowsScreen.fromRoute(
                    StudentRowsSource.performance,
                    state,
                  ),
                ),
              ],
            ),
          ],
        );
        addTearDown(router.dispose);
        await tester.pumpWidget(
          ProviderScope(
            overrides: [
              studentRowsProvider.overrideWith((ref, query) async => _rows()),
            ],
            child: MaterialApp.router(routerConfig: router),
          ),
        );
        await tester.pumpAndSettle();
        if (pushed) {
          router.push('$_path?$_period');
          await tester.pumpAndSettle();
        }

        await _tapText(tester, 'Present 2');
        await _tapText(tester, 'Absent 1');
        router.pop();
        await tester.pumpAndSettle();

        expect(find.text('the report'), findsOneWidget);
        expect(find.byType(StudentRowsScreen), findsNothing);
      },
    );
  }
}
