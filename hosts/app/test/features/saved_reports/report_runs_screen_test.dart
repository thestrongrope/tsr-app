import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/saved_reports/models/report_history.dart';
import 'package:the_strong_rope/features/saved_reports/providers/report_make_provider.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';
import 'package:the_strong_rope/features/saved_reports/screens/report_runs_screen.dart';
import 'package:the_strong_rope/features/saved_reports/widgets/report_run_text.dart';

/// A server in memory: a change shows only when the runs are asked again.
class _Reports implements SavedReportsRepository {
  bool canOpen = true;
  List<ReportRun> kept = [
    ReportRun(
      id: 2,
      ranAt: DateTime(2026, 12, 28, 14, 5),
      gender: 2,
      level: 'BILAL',
      country: 'India',
      city: 'Mumbai',
      search: 'SM',
      from: '2026-12-01',
      to: '2026-12-10',
      datesChosen: true,
      rows: 7,
    ),
    ReportRun(
      id: 1,
      ranAt: DateTime(2026, 12, 20, 9),
      app: 'Claude',
      gender: 1,
      from: '2026-11-22',
      to: '2026-12-20',
      rows: 1,
    ),
  ];
  final List<String> changes = [];
  ApiException? refuse;

  @override
  Future<ReportRuns> runs(String key, int count) async => ReportRuns(
    key: key,
    title: 'Forms filled late',
    canOpen: canOpen,
    runs: [...kept],
  );

  @override
  Future<void> removeRun(String key, int id) async {
    final failure = refuse;
    if (failure != null) throw failure;
    changes.add('remove $key $id');
    kept.removeWhere((r) => r.id == id);
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Future<_Reports> _pump(
  WidgetTester tester, {
  _Reports? reports,
  Size size = const Size(800, 3000),
  double textScale = 1,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final server = reports ?? _Reports();
  final router = GoRouter(
    routes: [
      GoRoute(
        path: '/',
        builder: (context, _) => Scaffold(
          body: TextButton(
            onPressed: () => context.push('/runs'),
            child: const Text('to runs'),
          ),
        ),
      ),
      GoRoute(
        path: '/runs',
        builder: (_, _) => ReportRunsScreen(reportKey: 'forms-late'),
      ),
      GoRoute(
        path: '${AppRoutes.adminSavedReports}/:key',
        builder: (_, state) => Scaffold(
          appBar: AppBar(),
          body: Text('opened ${state.uri} ${state.extra ?? ''}'.trim()),
        ),
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        currentUserProvider.overrideWithValue(null),
        savedReportsRepositoryProvider.overrideWithValue(server),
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
  await _tap(tester, find.text('to runs'));
  return server;
}

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.pumpAndSettle();
  await tester.ensureVisible(finder);
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Finder _in(int id, String label) => find.descendant(
  of: find.byKey(ValueKey('run-$id')),
  matching: find.text(label),
);

Finder _dialog(String label) =>
    find.descendant(of: find.byType(AlertDialog), matching: find.text(label));

void main() {
  testWidgets('TC-REP-R163-01 each run shows its time, filters, dates, rows '
      'and source', (tester) async {
    await _pump(tester);

    expect(find.text('Forms filled late'), findsOneWidget);
    expect(find.text(opensOnTodaysFigures), findsOneWidget);
    expect(_in(2, '28 Dec 2026, 2:05 PM'), findsOneWidget);
    expect(
      _in(2, 'Ladies · BILAL · India · Mumbai · search "SM"'),
      findsOneWidget,
    );
    expect(_in(2, '1 Dec 2026 to 10 Dec 2026'), findsOneWidget);
    expect(_in(2, '7 rows, from TSR'), findsOneWidget);
    expect(_in(1, 'Gents'), findsOneWidget);
    expect(_in(1, 'Usual period'), findsOneWidget);
    expect(_in(1, '1 row, from Claude'), findsOneWidget);
  });

  testWidgets('TC-REP-R165-01 a run opens with exactly its filters', (
    tester,
  ) async {
    await _pump(tester);

    await _tap(tester, _in(2, 'Open'));
    expect(
      find.text(
        'opened /admin/reports/saved/forms-late?gender=2&level=BILAL'
        '&country=India&city=Mumbai&from=2026-12-01&to=2026-12-10 SM',
      ),
      findsOneWidget,
    );
    await tester.pageBack();

    await _tap(tester, _in(1, 'Gents'));
    expect(
      find.text('opened /admin/reports/saved/forms-late?gender=1'),
      findsOneWidget,
    );
  });

  testWidgets('a run made meanwhile shows on coming back', (tester) async {
    final server = await _pump(tester);
    await _tap(tester, _in(2, 'Open'));
    server.kept.add(const ReportRun(id: 3, gender: 1));

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('run-3')), findsOneWidget);
  });

  testWidgets('TC-REP-R168-02 removing a run asks first, and the page is left '
      'with the last one', (tester) async {
    final server = await _pump(tester);

    await _tap(tester, _in(2, 'Remove'));
    await _tap(tester, _dialog('Cancel'));
    expect(server.changes, isEmpty);

    await _tap(tester, _in(2, 'Remove'));
    await _tap(tester, _dialog('Remove'));
    expect(server.changes.single, 'remove forms-late 2');
    expect(find.byKey(const ValueKey('run-2')), findsNothing);
    expect(find.byKey(const ValueKey('run-1')), findsOneWidget);

    await _tap(tester, _in(1, 'Remove'));
    await _tap(tester, _dialog('Remove'));
    expect(find.byType(ReportRunsScreen), findsNothing);
    expect(find.text('to runs'), findsOneWidget);
  });

  testWidgets('a refused removal says why and keeps the run', (tester) async {
    final server = await _pump(tester);
    server.refuse = const ApiException('There is no such run.', 404);

    await _tap(tester, _in(2, 'Remove'));
    await _tap(tester, _dialog('Remove'));

    expect(find.text('There is no such run.'), findsOneWidget);
    expect(find.byKey(const ValueKey('run-2')), findsOneWidget);
  });

  testWidgets('TC-REP-R170-02 the runs of one that cannot be opened are '
      'listed, do not open, and the page says so', (tester) async {
    await _pump(tester, reports: _Reports()..canOpen = false);

    expect(find.text(opensOnTodaysFigures), findsNothing);
    expect(
      find.text(
        'This cannot be opened here any more, so its runs are only listed.',
      ),
      findsOneWidget,
    );
    expect(_in(2, 'Open'), findsNothing);
    await _tap(tester, _in(2, '7 rows, from TSR'));
    expect(find.textContaining('opened /'), findsNothing);
  });

  testWidgets('it fits a phone with large text', (tester) async {
    await _pump(tester, size: const Size(360, 4000), textScale: 2);

    expect(tester.takeException(), isNull);
  });
}
