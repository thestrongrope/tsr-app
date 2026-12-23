import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/reports/models/summary_report.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/summary_report_screen.dart';
import 'package:the_strong_rope/features/reports/widgets/figure_link.dart';

import 'card_columns_expect.dart';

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

SummaryClass _class(
  String name,
  String level, {
  int expected = 12,
  SummarySubjects? subjects,
}) => SummaryClass(
  classId: 1,
  level: level,
  className: name,
  teacher: 'Teacher $name',
  expected: expected,
  conducted: 8,
  notFilled: 1,
  notConducted: 3,
  avgStudents: 14,
  avgDuration: 55,
  percentNotFilled: 8,
  percentConduction: 67,
  percentAttendance: 73,
  subjects: subjects,
);

const _subjects = SummarySubjects(
  arabic: SubjectFigure(count: 4, percent: 50),
  aqaed: SubjectFigure(count: 2, percent: 25),
  ahkam: SubjectFigure(count: 1, percent: 13),
  akhlaq: SubjectFigure(count: 0, percent: 0),
  other: SubjectFigure(count: 3, percent: 38),
);

SummaryReport _report({
  List<SummaryClass>? classes,
  String? periodFrom = '2026-06-28',
  String? periodTo = '2026-10-31',
}) => SummaryReport(
  gender: 1,
  from: '07-2026',
  to: '10-2026',
  periodFrom: periodFrom,
  periodTo: periodTo,
  levels: const ['AMMAR', 'BILAL'],
  classes:
      classes ??
      [_class('A1', 'AMMAR', subjects: _subjects), _class('B1', 'BILAL')],
);

Widget _wrap(
  Future<SummaryReport> Function(SummaryQuery) load, {
  ShareSummary? share,
  List<String> permissions = const ['reports:read:gender'],
  bool widePlatform = false,
}) {
  return ProviderScope(
    key: UniqueKey(),
    overrides: [
      wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      permissionsProvider.overrideWith((ref) => _FixedPermissions(permissions)),
      summaryReportProvider.overrideWith((ref, query) => load(query)),
      if (share != null) shareSummaryProvider.overrideWithValue(share),
    ],
    child: const MaterialApp(home: SummaryReportScreen()),
  );
}

void main() {
  testWidgets('shows each class\'s figures and its subjects where it has any', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    expect(find.text('A1 · AMMAR'), findsOneWidget);
    for (final figure in [
      'Conduction 67%',
      'Attendance 73%',
      'Conducted 8',
      'of 12',
      '1 not filled',
      '3 not conducted',
      'Avg 14 students',
      '55 min',
    ]) {
      expect(find.text(figure), findsNWidgets(2), reason: figure);
    }
    for (final figure in [
      'Arabic 4 (50%)',
      'Aqaed 2 (25%)',
      'Ahkam 1 (13%)',
      'Akhlaq 0 (0%)',
      'Other 3 (38%)',
    ]) {
      expect(find.text(figure), findsOneWidget, reason: 'only A1 has $figure');
    }
  });

  testWidgets('opens on the last three months to now', (tester) async {
    final queries = <SummaryQuery>[];
    await tester.pumpWidget(
      _wrap((query) async {
        queries.add(query);
        return _report();
      }),
    );
    await tester.pumpAndSettle();

    final now = DateTime.now();
    String mm(DateTime d) => '${d.month.toString().padLeft(2, '0')}-${d.year}';
    expect(queries.single.from, mm(DateTime(now.year, now.month - 3)));
    expect(queries.single.to, mm(now));
  });

  testWidgets('a level chip narrows the classes without a new request', (
    tester,
  ) async {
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

    expect(find.text('B1 · BILAL'), findsOneWidget);
    expect(find.text('A1 · AMMAR'), findsNothing);
    expect(requests, 1);
  });

  testWidgets('a period with no sessions says so', (tester) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(classes: [_class('A1', 'AMMAR', expected: 0)]),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      find.text('No sessions were recorded in this period.'),
      findsOneWidget,
    );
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

    expect(find.text('A1 · AMMAR'), findsOneWidget);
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

  testWidgets('Share as Excel sends the months and level on screen', (
    tester,
  ) async {
    final shared = <(SummaryQuery, String?, ReportFormat)>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (query, level, format) async =>
            shared.add((query, level, format)),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as Excel'));
    await tester.pumpAndSettle();

    expect(shared, hasLength(1));
    final (query, level, format) = shared.single;
    expect(query.gender, 1);
    expect(query.from, isNot(query.to));
    expect(level, 'BILAL');
    expect(format, ReportFormat.xlsx);
  });

  testWidgets('a failed download says so and leaves the report as it was', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (query, level, format) async => throw Exception('offline'),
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
    expect(find.text('A1 · AMMAR'), findsOneWidget);
    final menu = tester.widget<PopupMenuButton<ReportFormat>>(
      find.byType(PopupMenuButton<ReportFormat>),
    );
    expect(menu.enabled, isTrue);
  });

  testWidgets('there is nothing to share while the report is loading', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) => Completer<SummaryReport>().future));
    await tester.pump();

    expect(find.byTooltip('Share'), findsNothing);
  });

  testWidgets('searching narrows the classes by code or teacher', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'teacher b1');
    await tester.pumpAndSettle();
    expect(find.text('B1 · BILAL'), findsOneWidget);
    expect(find.text('A1 · AMMAR'), findsNothing);

    await tester.enterText(find.byType(TextField), 'nobody');
    await tester.pumpAndSettle();
    expect(find.text('No classes match your search.'), findsOneWidget);
  });

  const address =
      '/admin/reports/class-sessions/1?from=2026-06-28&to=2026-10-31&show=';

  /// The screen under a router that records each history page opened.
  Future<List<(String, Object?)>> pumpLinks(
    WidgetTester tester,
    SummaryReport report, {
    double width = 800,
    double textScale = 1,
  }) async {
    tester.view.physicalSize = Size(width, 3000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final opened = <(String, Object?)>[];
    final router = GoRouter(
      routes: [
        GoRoute(path: '/', builder: (_, _) => const SummaryReportScreen()),
        GoRoute(
          path: '/admin/reports/class-sessions/:classId',
          builder: (_, state) {
            opened.add((state.uri.toString(), state.extra));
            return const Scaffold();
          },
        ),
      ],
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          permissionsProvider.overrideWith(
            (ref) => _FixedPermissions(const ['reports:read:gender']),
          ),
          summaryReportProvider.overrideWith((ref, query) async => report),
        ],
        child: MaterialApp.router(
          routerConfig: router,
          builder: (context, child) => MediaQuery(
            data: MediaQuery.of(
              context,
            ).copyWith(textScaler: TextScaler.linear(textScale)),
            child: child!,
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();
    return opened;
  }

  SummaryReport one({
    SummarySubjects? subjects = _subjects,
    String? periodFrom = '2026-06-28',
    String? periodTo = '2026-10-31',
  }) => _report(
    classes: [_class('A1', 'AMMAR', subjects: subjects)],
    periodFrom: periodFrom,
    periodTo: periodTo,
  );

  Finder link(String figure) => find.descendant(
    of: find.widgetWithText(FigureLink, figure),
    matching: find.byType(InkWell),
  );

  group('figures open the class\'s sessions', () {
    for (final (figure, show) in [
      ('Conduction 67%', 'conducted'),
      ('Conducted 8', 'conducted'),
      ('Attendance 73%', 'conducted'),
      ('Avg 14 students', 'conducted'),
      ('55 min', 'timed'),
      ('1 not filled', 'not_filled'),
      ('3 not conducted', 'not_conducted'),
      ('Arabic 4 (50%)', 'arabic'),
      ('Aqaed 2 (25%)', 'aqaed'),
      ('Ahkam 1 (13%)', 'ahkam'),
      ('Other 3 (38%)', 'other'),
    ]) {
      testWidgets('$figure opens show=$show', (tester) async {
        final opened = await pumpLinks(tester, one());

        await tester.tap(find.text(figure));
        await tester.pumpAndSettle();

        expect(opened.toSet(), {('$address$show', 'A1 · AMMAR')});
      });
    }

    testWidgets('of expected and a subject never taught are plain', (
      tester,
    ) async {
      await pumpLinks(tester, one());

      expect(link('of 12'), findsNothing);
      expect(link('Akhlaq 0 (0%)'), findsNothing);
      expect(link('Conducted 8'), findsOneWidget);
    });

    testWidgets('zero and negative figures are plain', (tester) async {
      await pumpLinks(
        tester,
        _report(
          classes: [
            const SummaryClass(
              classId: 1,
              level: 'AMMAR',
              className: 'A1',
              teacher: '',
              expected: 4,
              conducted: 0,
              notFilled: -1,
              notConducted: 0,
              avgStudents: 0,
              avgDuration: 0,
              percentNotFilled: 0,
              percentConduction: 0,
              percentAttendance: 0,
            ),
          ],
        ),
      );

      expect(find.text('-1 not filled'), findsOneWidget);
      expect(find.byType(FigureLink), findsWidgets);
      expect(
        find.descendant(
          of: find.byType(FigureLink),
          matching: find.byType(InkWell),
        ),
        findsNothing,
      );
    });

    for (final (from, to) in [(null, null), ('2026-06-28', null)]) {
      testWidgets('every figure is plain with the period $from to $to', (
        tester,
      ) async {
        await pumpLinks(tester, one(periodFrom: from, periodTo: to));

        expect(find.text('Conducted 8'), findsOneWidget);
        expect(find.textContaining('Counted:'), findsNothing);
        expect(
          find.descendant(
            of: find.byType(FigureLink),
            matching: find.byType(InkWell),
          ),
          findsNothing,
        );
      });
    }

    testWidgets('states the days the server counted', (tester) async {
      await pumpLinks(tester, one());

      expect(
        find.text('Counted: 2026-06-28 to 2026-10-31 (whole weeks)'),
        findsOneWidget,
      );
    });

    testWidgets('states them when nothing was recorded too', (tester) async {
      await pumpLinks(
        tester,
        _report(classes: [_class('A1', 'AMMAR', expected: 0)]),
      );

      expect(
        find.text('Counted: 2026-06-28 to 2026-10-31 (whole weeks)'),
        findsOneWidget,
      );
    });

    testWidgets('fits a narrow screen with large text', (tester) async {
      await pumpLinks(tester, one(), width: 320, textScale: 2);

      expect(tester.takeException(), isNull);
    });
  });

  group('on a wide window', () {
    final first = find.text('A1 · AMMAR');
    final second = find.text('B1 · BILAL');

    testWidgets('the classes sit side by side', (tester) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(
        _wrap((_) async => _report(), widePlatform: true),
      );
      await tester.pumpAndSettle();

      expectSideBySide(tester, first, second);
    });

    testWidgets('a tablet keeps the classes in one column', (tester) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(_wrap((_) async => _report()));
      await tester.pumpAndSettle();

      expectStacked(tester, first, second);
    });
  });
}
