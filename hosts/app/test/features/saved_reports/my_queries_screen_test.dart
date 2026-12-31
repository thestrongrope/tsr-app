import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/saved_reports/models/report_history.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/saved_reports/providers/report_make_provider.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';
import 'package:the_strong_rope/features/saved_reports/screens/my_queries_screen.dart';
import 'package:the_strong_rope/features/saved_reports/widgets/report_run_text.dart';

/// A server in memory: a change shows only when the lists are asked again.
class _Reports implements SavedReportsRepository {
  Map<String, String?> shortNames = {'made-1': null, 'made-2': 'mumbai'};
  List<HistoryEntry> entries = [
    HistoryEntry(
      key: 'asked-12',
      title: 'Held by level',
      description: 'One row for each level',
      app: 'Claude Code',
      lastRunAt: DateTime(2026, 12, 28, 12),
      times: 3,
      canOpen: true,
      canSave: true,
      last: const ReportRun(id: 5, gender: 2, level: 'BILAL', city: 'Mumbai'),
    ),
    HistoryEntry(
      key: 'asked-13',
      title: 'Attendance of SM2',
      lastRunAt: DateTime(2026, 12, 20),
      canOpen: true,
      last: const ReportRun(
        search: 'SM2',
        from: '2026-12-01',
        to: '2026-12-10',
        datesChosen: true,
      ),
    ),
    const HistoryEntry(
      key: 'asked-14',
      title: 'Held in December',
      canOpen: true,
      canSave: true,
      needsDays: true,
      last: ReportRun(from: '2026-12-01', to: '2026-12-10', datesChosen: true),
    ),
    const HistoryEntry(
      key: 'asked-15',
      title: 'About one student',
      times: 2,
      last: ReportRun(),
    ),
    const HistoryEntry(
      key: 'forms-late',
      title: 'Forms filled late',
      canOpen: true,
      last: ReportRun(
        id: 9,
        gender: 1,
        country: 'India',
        search: 'SM',
        from: '2026-12-01',
        to: '2026-12-28',
      ),
    ),
    const HistoryEntry(
      key: 'made-3',
      title: 'A report that is no longer there',
      last: ReportRun(id: 8),
    ),
  ];
  final List<String> changes = [];
  ApiException? refuse;

  void _record(String change) {
    final failure = refuse;
    if (failure != null) throw failure;
    changes.add(change);
  }

  @override
  Future<List<SavedReportGroup>> list() async => [
    const SavedReportGroup(
      title: 'Ready made',
      reports: [
        SavedReportEntry(key: 'weekly', title: 'Weekly', description: ''),
      ],
    ),
    SavedReportGroup(
      title: 'My reports',
      reports: [
        for (final MapEntry(:key, :value) in shortNames.entries)
          SavedReportEntry(
            key: key,
            title: 'Report $key',
            description: 'Made by you',
            shortName: value,
            madeWith: key == 'made-2' ? 'Claude' : null,
            lastRunAt: key == 'made-2' ? DateTime(2026, 12, 27) : null,
            times: key == 'made-2' ? 4 : 0,
            mine: true,
          ),
      ],
    ),
  ];

  @override
  Future<List<HistoryEntry>> history(int count) async => [...entries];

  @override
  Future<void> setShortName(String key, String? shortName) async {
    _record('name $key $shortName');
    shortNames[key] = shortName;
  }

  @override
  Future<String> saveQuestion(
    String key, {
    required String shortName,
    int? days,
  }) async {
    _record('save $key $shortName $days');
    shortNames['made-9'] = shortName;
    return 'made-9';
  }

  @override
  Future<void> remove(String key) async {
    _record('remove $key');
    shortNames.remove(key);
  }

  @override
  Future<void> removeHistory(String key) async {
    _record('forget $key');
    entries.removeWhere((e) => e.key == key);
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
      GoRoute(path: '/', builder: (_, _) => const MyQueriesScreen()),
      GoRoute(
        path: '${AppRoutes.adminSavedReports}/:key',
        builder: (_, state) => Scaffold(
          appBar: AppBar(),
          body: Text('opened ${state.uri} ${state.extra ?? ''}'.trim()),
        ),
      ),
      GoRoute(
        path: '${AppRoutes.adminMyQueries}/:key',
        builder: (_, state) => Scaffold(
          appBar: AppBar(),
          body: Text('runs of ${state.pathParameters['key']}'),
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
  await tester.pumpAndSettle();
  return server;
}

Finder _in(String key, String label) =>
    find.descendant(of: find.byKey(ValueKey(key)), matching: find.text(label));

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Finder _dialog(Finder finder) =>
    find.descendant(of: find.byType(AlertDialog), matching: finder);

void main() {
  testWidgets('TC-REP-R166-01 the person\'s own reports are listed with '
      'their short name, app, last run and count', (tester) async {
    await _pump(tester);

    expect(find.text('My reports'), findsOneWidget);
    expect(find.text('History'), findsOneWidget);
    expect(find.text('Weekly'), findsNothing, reason: 'not the person\'s own');
    expect(_in('saved-made-1', 'No short name'), findsOneWidget);
    expect(_in('saved-made-1', 'Not run yet'), findsOneWidget);
    expect(_in('saved-made-1', 'Runs'), findsNothing);
    expect(_in('saved-made-2', 'Short name: mumbai'), findsOneWidget);
    expect(_in('saved-made-2', 'Made with Claude'), findsOneWidget);
    expect(
      _in('saved-made-2', 'Last run 27 Dec 2026, 4 times'),
      findsOneWidget,
    );
  });

  testWidgets('the history says when, how often, from where and with which '
      'filters', (tester) async {
    await _pump(tester);

    expect(find.text(opensOnTodaysFigures), findsOneWidget);
    expect(
      _in(
        'history-asked-12',
        'Last run 28 Dec 2026, 3 times, from Claude Code',
      ),
      findsOneWidget,
    );
    expect(_in('history-asked-12', 'Ladies · BILAL · Mumbai'), findsOneWidget);
    expect(_in('history-asked-13', 'search "SM2"'), findsOneWidget);
    expect(
      _in('history-asked-13', '1 Dec 2026 to 10 Dec 2026'),
      findsOneWidget,
    );
    expect(
      _in('history-forms-late', 'Gents · India · search "SM"'),
      findsOneWidget,
    );
    expect(_in('history-forms-late', 'Usual period'), findsOneWidget);
  });

  testWidgets('a saved one opens by its key', (tester) async {
    await _pump(tester);

    await _tap(tester, _in('saved-made-1', 'Open'));

    expect(find.text('opened /admin/reports/saved/made-1'), findsOneWidget);
  });

  for (final (title, address) in const [
    ('Held by level', 'asked-12?gender=2&level=BILAL&city=Mumbai'),
    ('Attendance of SM2', 'asked-13?from=2026-12-01&to=2026-12-10 SM2'),
    // The usual period is counted from today again, so no dates are passed.
    ('Forms filled late', 'forms-late?gender=1&country=India SM'),
  ]) {
    testWidgets(
      'TC-REP-R164-01 $title opens with the filters of its last run',
      (tester) async {
        await _pump(tester);

        await _tap(tester, find.text(title));

        expect(
          find.text('opened /admin/reports/saved/$address'),
          findsOneWidget,
        );
      },
    );
  }

  testWidgets('TC-REP-R170-01 one that cannot be opened says so', (
    tester,
  ) async {
    await _pump(tester);

    await _tap(tester, find.text('About one student'));
    await _tap(tester, find.text('A report that is no longer there'));

    expect(find.textContaining('opened /'), findsNothing);
    expect(_in('history-asked-15', 'Open'), findsNothing);
    expect(
      _in(
        'history-asked-15',
        'It does not open here. A question about one student is run again '
            'in your AI app.',
      ),
      findsOneWidget,
    );
    expect(
      _in('history-made-3', 'It can no longer be opened here.'),
      findsOneWidget,
    );
  });

  testWidgets('Runs is offered where there are runs, and opens them', (
    tester,
  ) async {
    await _pump(tester);
    expect(_in('history-asked-13', 'Runs'), findsNothing);

    await _tap(tester, _in('history-asked-12', 'Runs'));
    expect(find.text('runs of asked-12'), findsOneWidget);
  });

  testWidgets('the lists are fresh after coming back', (tester) async {
    final server = await _pump(tester);
    await _tap(tester, _in('saved-made-2', 'Runs'));
    server.shortNames['made-1'] = 'after';
    server.entries.removeWhere((e) => e.key == 'asked-12');

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(_in('saved-made-1', 'Short name: after'), findsOneWidget);
    expect(find.text('Held by level'), findsNothing);
  });

  testWidgets('a short name is set, changed and cleared, and the list is '
      'fresh each time', (tester) async {
    final server = await _pump(tester);

    await _tap(tester, _in('saved-made-1', 'Give a short name'));
    await tester.enterText(_dialog(find.byType(TextField)), ' weekly ');
    await tester.pump();
    await _tap(tester, _dialog(find.text('Save')));
    expect(server.changes.last, 'name made-1 weekly');
    expect(_in('saved-made-1', 'Short name: weekly'), findsOneWidget);

    await _tap(tester, _in('saved-made-1', 'Change short name'));
    expect(_dialog(find.text('weekly')), findsOneWidget);
    await tester.enterText(_dialog(find.byType(TextField)), 'monthly');
    await tester.pump();
    await _tap(tester, _dialog(find.text('Save')));
    expect(_in('saved-made-1', 'Short name: monthly'), findsOneWidget);

    await _tap(tester, _in('saved-made-1', 'Change short name'));
    await _tap(tester, _dialog(find.text('Remove short name')));
    expect(server.changes.last, 'name made-1 null');
    expect(_in('saved-made-1', 'No short name'), findsOneWidget);
  });

  testWidgets('a refused short name shows the server\'s words and keeps the '
      'dialog', (tester) async {
    final server = await _pump(tester);
    server.refuse = const ApiException(
      'You already use the short name mumbai',
      422,
    );

    await _tap(tester, _in('saved-made-1', 'Give a short name'));
    await tester.enterText(_dialog(find.byType(TextField)), 'mumbai');
    await tester.pump();
    await _tap(tester, _dialog(find.text('Save')));

    expect(
      _dialog(find.text('You already use the short name mumbai')),
      findsOneWidget,
    );
    expect(_in('saved-made-1', 'No short name'), findsOneWidget);
  });

  testWidgets('a latest one is saved under a short name, with no days to '
      'choose', (tester) async {
    final server = await _pump(tester);

    await _tap(tester, _in('history-asked-12', 'Save'));
    expect(_dialog(find.byType(DropdownButtonFormField<int>)), findsNothing);
    await tester.enterText(_dialog(find.byType(TextField)), 'levels');
    await tester.pump();
    await _tap(tester, _dialog(find.text('Save')));

    expect(server.changes.single, 'save asked-12 levels null');
    expect(_in('saved-made-9', 'Short name: levels'), findsOneWidget);
  });

  testWidgets('one with fixed days asks how many days to cover', (
    tester,
  ) async {
    final server = await _pump(tester);

    await _tap(tester, _in('history-asked-14', 'Save'));
    await tester.enterText(_dialog(find.byType(TextField)), 'held');
    await tester.pump();
    await _tap(tester, _dialog(find.byType(DropdownButtonFormField<int>)));
    await _tap(tester, find.text('The last 90 days').last);
    await _tap(tester, _dialog(find.text('Save')));

    expect(server.changes.single, 'save asked-14 held 90');
  });

  testWidgets('one with a search offers no Save and says why', (tester) async {
    await _pump(tester);

    expect(_in('history-asked-13', 'Save'), findsNothing);
    expect(
      _in('history-asked-13', 'It has a search, so it cannot be saved.'),
      findsOneWidget,
    );
  });

  for (final (row, change, title) in const [
    ('saved-made-1', 'remove made-1', 'Report made-1'),
    ('history-asked-12', 'forget asked-12', 'Held by level'),
  ]) {
    testWidgets('TC-REP-R168-01 $change asks first, and then it is gone', (
      tester,
    ) async {
      final server = await _pump(tester);

      await _tap(tester, _in(row, 'Remove'));
      await _tap(tester, _dialog(find.text('Cancel')));
      expect(server.changes, isEmpty);

      await _tap(tester, _in(row, 'Remove'));
      await _tap(tester, _dialog(find.text('Remove')));
      expect(server.changes.single, change);
      expect(find.text(title), findsNothing);
    });
  }

  testWidgets('a refused removal says why and keeps the row', (tester) async {
    final server = await _pump(tester);
    server.refuse = const ApiException('Not yours to remove.', 403);

    await _tap(tester, _in('saved-made-1', 'Remove'));
    await _tap(tester, _dialog(find.text('Remove')));

    expect(find.text('Not yours to remove.'), findsOneWidget);
    expect(find.text('Report made-1'), findsOneWidget);
  });

  testWidgets('the lists are asked again from the page', (tester) async {
    final server = await _pump(tester);
    server.shortNames['made-1'] = 'elsewhere';

    await _tap(tester, find.byTooltip('Refresh the lists'));

    expect(_in('saved-made-1', 'Short name: elsewhere'), findsOneWidget);
  });

  testWidgets('empty lists say so', (tester) async {
    await _pump(
      tester,
      reports: _Reports()
        ..shortNames = {}
        ..entries = [],
    );

    expect(find.text('You have not saved any yet.'), findsOneWidget);
    expect(
      find.text(
        'Reports and queries you run appear here, in TSR or through an AI app.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('it fits a phone with large text', (tester) async {
    await _pump(tester, size: const Size(360, 6000), textScale: 2);

    expect(tester.takeException(), isNull);
  });
}
