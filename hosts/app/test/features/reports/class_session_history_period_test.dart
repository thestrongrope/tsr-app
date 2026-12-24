import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/reports/models/class_sessions_report.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/repositories/reports_repository.dart';
import 'package:the_strong_rope/features/reports/screens/class_sessions_screen.dart';

// A class's session history over a period, opened by a Class summary figure
// (416).

Map<String, dynamic> _session(
  String date, {
  bool held = true,
  int? duration,
  int present = 0,
  int marked = 0,
  List<String> subjects = const [],
}) => {
  'date': date,
  'held': held,
  'reason': held ? null : 'Eid',
  'quran': '',
  'arabic': '',
  'aqaed': '',
  'ahkam': '',
  'akhlaq': '',
  'other': '',
  'duration': duration,
  'present': present,
  'marked': marked,
  'subjects': subjects,
};

Map<String, dynamic> _json({
  String? from = '2026-11-01',
  String? to = '2026-11-28',
  List<Map<String, dynamic>>? sessions,
  List<String> notFilled = const ['2026-11-22'],
}) => {
  'sessions':
      sessions ??
      [
        _session(
          '2026-11-15',
          duration: 45,
          present: 12,
          marked: 15,
          subjects: ['arabic', 'ahkam'],
        ),
        _session('2026-11-08', present: 9, marked: 14),
        _session('2026-11-01', held: false),
      ],
  'from': from,
  'to': to,
  'notFilled': from == null ? null : notFilled,
};

/// As a server from before the period: no new field at all.
Map<String, dynamic> _old() => {
  'sessions': [
    {'date': '2026-11-15', 'held': true, 'quran': '', 'arabic': 'Alphabet'},
    {'date': '2026-11-01', 'held': false, 'reason': 'Eid'},
  ],
};

const _path = '/admin/reports/class-sessions/7';
const _period = 'from=2026-11-01&to=2026-11-28';
const _sentence = 'A form filled on another day covers the nearest class date.';

Future<GoRouter> _pump(
  WidgetTester tester, {
  String location = '$_path?$_period',
  Future<ClassSessionHistory> Function(ClassSessionHistoryQuery)? load,
  List<ClassSessionHistoryQuery>? asked,
  double width = 800,
  double textScale = 1,
}) async {
  tester.view.physicalSize = Size(width, 3000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final router = GoRouter(
    initialLocation: '/',
    routes: [
      GoRoute(path: '/', builder: (_, _) => const Scaffold()),
      GoRoute(
        path: '/admin/reports/class-sessions/:classId',
        builder: (_, state) => ClassSessionHistoryScreen.fromRoute(state),
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        classSessionHistoryProvider.overrideWith((ref, query) {
          asked?.add(query);
          return load == null
              ? Future.value(ClassSessionHistory.fromJson(_json()))
              : load(query);
        }),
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
  router.push(location, extra: 'A1 · AMMAR');
  await tester.pumpAndSettle();
  return router;
}

Future<ClassSessionHistory> Function(ClassSessionHistoryQuery) _answer(
  Map<String, dynamic> body,
) =>
    (_) async => ClassSessionHistory.fromJson(body);

/// The address of the pushed page on top.
String _location(GoRouter router) =>
    (router.routerDelegate.currentConfiguration.last as ImperativeRouteMatch)
        .matches
        .uri
        .toString();

Future<void> _tapText(WidgetTester tester, String text) async {
  await tester.tap(find.text(text));
  await tester.pumpAndSettle();
}

class _AnsweringApi implements ApiClient {
  final List<(String, Map<String, dynamic>?)> asked = [];

  @override
  Future<T> get<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    asked.add((path, queryParameters));
    return <String, dynamic>{'sessions': <dynamic>[]} as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  test('the model reads the new fields, and their absence as nothing', () {
    final history = ClassSessionHistory.fromJson(_json());
    expect(history.from, '2026-11-01');
    expect(history.to, '2026-11-28');
    expect(history.notFilled, ['2026-11-22']);
    final first = history.sessions.first;
    expect(first.duration, 45);
    expect(first.present, 12);
    expect(first.marked, 15);
    expect(first.subjects, ['arabic', 'ahkam']);

    final old = ClassSessionHistory.fromJson(_old());
    expect(old.from, isNull);
    expect(old.to, isNull);
    expect(old.notFilled, isEmpty);
    expect(old.sessions.first.duration, isNull);
    expect(old.sessions.first.present, isNull);
    expect(old.sessions.first.marked, isNull);
    expect(old.sessions.first.subjects, isEmpty);
  });

  test('the repository sends the days only when given', () async {
    final api = _AnsweringApi();
    final repository = ReportsRepository(apiClient: api);

    await repository.getClassSessionHistory(7);
    await repository.getClassSessionHistory(
      7,
      from: '2026-11-01',
      to: '2026-11-28',
    );

    expect(api.asked, hasLength(2));
    expect(api.asked.first.$1, '/reports/class-sessions/7');
    expect(api.asked.first.$2, isEmpty);
    expect(api.asked.last.$2, {'from': '2026-11-01', 'to': '2026-11-28'});
  });

  testWidgets('a period states its days, counts its chips and hides Share', (
    tester,
  ) async {
    final asked = <ClassSessionHistoryQuery>[];
    await _pump(tester, asked: asked);

    expect(asked, [(classId: 7, from: '2026-11-01', to: '2026-11-28')]);
    expect(find.text('A1 · AMMAR'), findsOneWidget);
    expect(find.text('2026-11-01 to 2026-11-28'), findsOneWidget);
    for (final chip in [
      'All 3',
      'Conducted 2',
      'With minutes 1',
      'Not conducted 1',
      'Not filled 1',
      'Arabic 1',
      'Ahkam 1',
    ]) {
      expect(find.widgetWithText(ChoiceChip, chip), findsOneWidget);
    }
    expect(find.textContaining('Aqaed'), findsNothing);
    expect(find.text('12 present of 15 marked'), findsOneWidget);
    expect(find.text('9 present of 14 marked'), findsOneWidget);
    expect(find.text('45 min'), findsOneWidget);
    expect(find.textContaining('present of 0'), findsNothing);
    expect(find.byTooltip('Share'), findsNothing);
    expect(find.text(_sentence), findsNothing);
  });

  testWidgets('the days shown are the server\'s', (tester) async {
    await _pump(
      tester,
      load: _answer(_json(from: '2026-10-25', to: '2026-12-05')),
    );

    expect(find.text('2026-10-25 to 2026-12-05'), findsOneWidget);
  });

  testWidgets('a chip filters without a new request and keeps the title', (
    tester,
  ) async {
    final asked = <ClassSessionHistoryQuery>[];
    final router = await _pump(tester, asked: asked);

    await _tapText(tester, 'Not conducted 1');

    expect(find.text('1 Nov 2026'), findsOneWidget);
    expect(find.text('15 Nov 2026'), findsNothing);
    expect(find.text('A1 · AMMAR'), findsOneWidget);
    expect(_location(router), '$_path?$_period&show=not_conducted');
    expect(asked, hasLength(1));

    router.pop();
    await tester.pumpAndSettle();
    expect(find.byType(ClassSessionHistoryScreen), findsNothing);
  });

  for (final (show, dates) in [
    ('conducted', ['15 Nov 2026', '8 Nov 2026']),
    ('timed', ['15 Nov 2026']),
    ('not_conducted', ['1 Nov 2026']),
    ('arabic', ['15 Nov 2026']),
    ('akhlaq', <String>[]),
    ('nonsense', ['15 Nov 2026', '8 Nov 2026', '1 Nov 2026']),
  ]) {
    testWidgets('show=$show lists its sessions', (tester) async {
      await _pump(tester, location: '$_path?$_period&show=$show');

      for (final date in ['15 Nov 2026', '8 Nov 2026', '1 Nov 2026']) {
        expect(
          find.text(date),
          dates.contains(date) ? findsOneWidget : findsNothing,
        );
      }
      expect(
        find.text('Nothing to show for this period.'),
        dates.isEmpty ? findsOneWidget : findsNothing,
      );
    });
  }

  testWidgets('not filled lists the dates and says how they are worked out', (
    tester,
  ) async {
    await _pump(tester, location: '$_path?$_period&show=not_filled');

    expect(find.text('Not filled'), findsOneWidget);
    expect(find.text(_sentence), findsOneWidget);
    expect(find.text('22 Nov 2026'), findsOneWidget);
    expect(find.text('15 Nov 2026'), findsNothing);
  });

  testWidgets('a class that filed no form still shows its not-filled dates', (
    tester,
  ) async {
    await _pump(
      tester,
      location: '$_path?$_period&show=not_filled',
      load: _answer(_json(sessions: [])),
    );

    expect(find.text('22 Nov 2026'), findsOneWidget);
    expect(find.text('All 0'), findsOneWidget);
    expect(find.textContaining('No sessions have been recorded'), findsNothing);
  });

  testWidgets('without a period there are no chips, and Share stays', (
    tester,
  ) async {
    await _pump(
      tester,
      location: '$_path?show=not_conducted',
      load: _answer(_json(from: null, to: null)),
    );

    expect(find.text('Choose dates'), findsOneWidget);
    expect(find.byType(ChoiceChip), findsNothing);
    expect(find.textContaining('marked'), findsNothing);
    expect(find.text('15 Nov 2026'), findsOneWidget);
    expect(find.byTooltip('Share'), findsOneWidget);
  });

  testWidgets('an old server ignoring the dates claims no period', (
    tester,
  ) async {
    await _pump(tester, load: _answer(_old()));

    expect(find.text('Choose dates'), findsOneWidget);
    expect(find.byType(ChoiceChip), findsNothing);
    expect(find.text('15 Nov 2026'), findsOneWidget);
    expect(find.text('1 Nov 2026'), findsOneWidget);
    expect(find.textContaining('marked'), findsNothing);
    expect(find.byTooltip('Share'), findsNothing);
  });

  testWidgets('new dates send a new request and keep the filter and title', (
    tester,
  ) async {
    final asked = <ClassSessionHistoryQuery>[];
    final router = await _pump(
      tester,
      location: '$_path?$_period&show=conducted',
      asked: asked,
      load: (query) async => ClassSessionHistory.fromJson(
        _json(
          from: query.from,
          to: query.to,
          sessions: [_session(query.from!)],
        ),
      ),
    );

    await _tapText(tester, '2026-11-01 to 2026-11-28');
    await tester.tap(find.byTooltip('Switch to input'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField).first, '10/05/2026');
    await tester.enterText(find.byType(TextField).last, '10/20/2026');
    await _tapText(tester, 'OK');

    expect(asked.map((q) => (q.from, q.to)), [
      ('2026-11-01', '2026-11-28'),
      ('2026-10-05', '2026-10-20'),
    ]);
    expect(find.text('2026-10-05 to 2026-10-20'), findsOneWidget);
    expect(find.text('5 Oct 2026'), findsOneWidget);
    expect(find.text('A1 · AMMAR'), findsOneWidget);
    expect(
      _location(router),
      '$_path?from=2026-10-05&to=2026-10-20&show=conducted',
    );
  });

  testWidgets('the date picker opens on a period that ends after today', (
    tester,
  ) async {
    await _pump(
      tester,
      load: _answer(_json(from: '2019-01-01', to: '2099-01-02')),
    );

    await _tapText(tester, '2019-01-01 to 2099-01-02');

    expect(tester.takeException(), isNull);
    expect(find.byType(DateRangePickerDialog), findsOneWidget);
  });

  testWidgets(
    'a refused period shows the server\'s words and keeps the dates',
    (tester) async {
      await _pump(
        tester,
        load: (_) async => throw const ApiException('Give both dates', 422),
      );

      expect(find.text('Give both dates'), findsOneWidget);
      expect(find.text('2026-11-01 to 2026-11-28'), findsOneWidget);
      expect(find.text('Try again'), findsOneWidget);
      expect(find.byTooltip('Share'), findsNothing);
    },
  );

  testWidgets('fits a narrow screen with large text', (tester) async {
    await _pump(tester, width: 320, textScale: 2);
    expect(tester.takeException(), isNull);

    await _tapText(tester, 'Not filled 1');
    expect(tester.takeException(), isNull);
  });
}
