import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report.dart';
import 'package:the_strong_rope/features/saved_reports/providers/saved_reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/screens/saved_report_rows_screen.dart';
import 'package:the_strong_rope/features/saved_reports/screens/saved_report_screen.dart';

import '../reports/card_columns_expect.dart';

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

/// Columns no real report has: the screen reads only what it is given.
const _columns = [
  SavedColumn(
    key: 'code',
    label: 'Room',
    kind: SavedColumnKind.text,
    rule: null,
    opens: false,
  ),
  SavedColumn(
    key: 'chairs',
    label: 'Chairs',
    kind: SavedColumnKind.number,
    rule: 'Every chair in the room.',
    opens: true,
  ),
  SavedColumn(
    key: 'fill',
    label: 'Filled',
    kind: SavedColumnKind.percent,
    rule: 'Chairs in use as a share of all chairs.',
    opens: false,
  ),
];

SavedReport _report({
  int gender = 1,
  List<int> genders = const [1],
  String? level,
  String? search,
  bool empty = false,
  SavedChoice country = const SavedChoice(),
  SavedChoice city = const SavedChoice(),
  SavedPeriod? period,
  List<SavedColumn> columns = _columns,
  List<SavedRow>? rows,
  SavedMade? made,
}) => SavedReport(
  made: made,
  title: 'Room use',
  scopeNote: 'Covers only your rooms.',
  filters: SavedFilters(
    gender: gender,
    genderChoices: genders,
    level: level,
    levelChoices: const ['AMMAR', 'BILAL'],
    search: search,
    country: country,
    city: city,
    period: period,
  ),
  columns: columns,
  rows: empty
      ? const []
      : rows ??
            const [
              SavedRow(id: 7, cells: ['SM2', 12, 33.3]),
            ],
);

const _rows = SavedRows(
  title: 'SM2',
  figure: 'Chairs',
  columns: [
    SavedColumn(
      key: 'name',
      label: 'Name',
      kind: SavedColumnKind.text,
      rule: null,
      opens: false,
    ),
  ],
  rows: [
    ['Red chair'],
  ],
);

Widget _wrap(
  Future<SavedReport> Function(SavedReportQuery) load, {
  List<SavedReportQuery>? asked,
  Future<SavedRows> Function(SavedRowsQuery)? rows,
  ShareSavedReport? share,
  bool wide = false,
}) => ProviderScope(
  key: UniqueKey(),
  overrides: [
    wideLayoutPlatformProvider.overrideWithValue(wide),
    permissionsProvider.overrideWith(
      (ref) => _FixedPermissions(const ['reports:read:all']),
    ),
    savedReportProvider.overrideWith((ref, query) {
      asked?.add(query);
      return load(query);
    }),
    if (rows != null)
      savedReportRowsProvider.overrideWith((ref, query) => rows(query)),
    if (share != null) shareSavedReportProvider.overrideWithValue(share),
  ],
  child: MaterialApp.router(
    routerConfig: GoRouter(
      routes: [
        GoRoute(
          path: '/',
          builder: (_, _) => SavedReportScreen(reportKey: 'rooms'),
        ),
        GoRoute(
          path: '${AppRoutes.adminSavedReports}/:key/rows/:id',
          builder: (_, state) =>
              SavedReportRowsScreen(query: savedRowsQueryOf(state)!),
        ),
      ],
    ),
  ),
);

Future<void> _type(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextField), text);
  await tester.pump(const Duration(milliseconds: 100));
}

Future<void> _settle(WidgetTester tester) async {
  await tester.pump(const Duration(milliseconds: 600));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('TC-REP-R3-03 the filters are shown and sent to the server', (
    tester,
  ) async {
    final asked = <SavedReportQuery>[];
    await tester.pumpWidget(
      _wrap(
        (q) async => _report(
          gender: q.gender ?? 1,
          genders: const [1, 2],
          level: q.level,
          search: q.search.isEmpty ? null : q.search,
        ),
        asked: asked,
      ),
    );
    await tester.pumpAndSettle();
    expect(asked.single, (
      reportKey: 'rooms',
      gender: null,
      level: null,
      search: '',
      country: null,
      city: null,
      from: null,
      to: null,
      opened: true,
    ));
    expect(find.text('Room use'), findsOneWidget);

    await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
    await tester.pumpAndSettle();
    expect(asked.last.level, 'BILAL');

    asked.clear();
    await _type(tester, 's');
    await _type(tester, 'sm');
    expect(asked, isEmpty, reason: 'still typing');
    await _settle(tester);
    expect(asked.single.search, 'sm');
    expect(asked.single.level, 'BILAL');
    expect(find.text('sm'), findsOneWidget, reason: 'the box keeps its text');

    await tester.tap(find.text('Ladies'));
    await tester.pumpAndSettle();
    expect(asked.last, (
      reportKey: 'rooms',
      gender: 2,
      level: null,
      search: 'sm',
      country: null,
      city: null,
      from: null,
      to: null,
      opened: false,
    ));
  });

  testWidgets('a single gender offers no choice', (tester) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    expect(find.byType(SegmentedButton<int>), findsNothing);
  });

  testWidgets('TC-REP-R9-02 a figure opens its rows; other cells do not', (
    tester,
  ) async {
    final opened = <SavedRowsQuery>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        rows: (q) async {
          opened.add(q);
          return _rows;
        },
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Filled: 33.3%'));
    await tester.pumpAndSettle();
    expect(opened, isEmpty, reason: 'the column does not open');

    await tester.tap(find.text('Chairs: 12'));
    await tester.pumpAndSettle();
    expect(opened.single, (
      reportKey: 'rooms',
      id: 7,
      figure: 'chairs',
      gender: 1,
      level: null,
      search: null,
      country: null,
      city: null,
      from: null,
      to: null,
    ));
    expect(find.text('SM2'), findsOneWidget);
    expect(find.text('Red chair'), findsOneWidget);
  });

  testWidgets('TC-REP-R64-02 a figure opens with the filters on screen', (
    tester,
  ) async {
    final opened = <SavedRowsQuery>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(level: 'AMMAR', search: 'sm & co'),
        rows: (q) async {
          opened.add(q);
          return _rows;
        },
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Chairs: 12'));
    await tester.pumpAndSettle();

    expect((opened.single.level, opened.single.search), ('AMMAR', 'sm & co'));
  });

  testWidgets('a wide window shows a table, and its figures open', (
    tester,
  ) async {
    useDesktopWindow(tester);
    final opened = <SavedRowsQuery>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        rows: (q) async {
          opened.add(q);
          return _rows;
        },
        wide: true,
      ),
    );
    await tester.pumpAndSettle();
    expect(find.byType(DataTable), findsOneWidget);

    await tester.tap(find.text('12'));
    await tester.pumpAndSettle();

    expect(opened.single.figure, 'chairs');
  });

  testWidgets('TC-REP-R10-02 the filters in force and the scope are shown', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap((_) async => _report(level: 'AMMAR', search: 'sm')),
    );
    await tester.pumpAndSettle();

    expect(find.text('Gents · AMMAR · search "sm"'), findsOneWidget);
    expect(find.text('Covers only your rooms.'), findsOneWidget);
  });

  testWidgets('TC-REP-R12-02 each figure rule is behind the info control', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();
    expect(find.text('Every chair in the room.'), findsNothing);

    await tester.tap(find.byTooltip('How the figures are worked out'));
    await tester.pumpAndSettle();

    expect(find.text('Every chair in the room.'), findsOneWidget);
    expect(
      find.text('Chairs in use as a share of all chairs.'),
      findsOneWidget,
    );
  });

  for (final status in [403, 422]) {
    testWidgets('TC-REP-R18-02 a $status refusal shows the reason', (
      tester,
    ) async {
      await tester.pumpWidget(
        _wrap((_) async => throw ApiException('Not for you.', status)),
      );
      await tester.pumpAndSettle();

      expect(find.text('Not for you.'), findsOneWidget);
      expect(find.text('Try again'), findsNothing);
      expect(find.byType(TextField), findsOneWidget);
      expect(find.byTooltip('Share'), findsNothing);
    });
  }

  for (final (status, message) in [
    (503, 'The report could not be prepared in time. Please try again.'),
    (0, 'No connection.'),
  ]) {
    testWidgets('a $status failure says why and Try again asks again', (
      tester,
    ) async {
      var requests = 0;
      await tester.pumpWidget(
        _wrap((_) async {
          requests++;
          if (requests == 1) throw ApiException(message, status);
          return _report();
        }),
      );
      await tester.pumpAndSettle();
      expect(find.text(message), findsOneWidget);

      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(find.text('Chairs: 12'), findsOneWidget);
    });
  }

  testWidgets('an unreadable answer offers Try again', (tester) async {
    await tester.pumpWidget(
      _wrap((_) async => throw const FormatException('bad')),
    );
    await tester.pumpAndSettle();

    expect(find.text('The report could not be loaded.'), findsOneWidget);
    expect(find.text('Try again'), findsOneWidget);
  });

  testWidgets('no rows says so and offers no Share', (tester) async {
    await tester.pumpWidget(_wrap((_) async => _report(empty: true)));
    await tester.pumpAndSettle();

    expect(find.text('There is nothing to show.'), findsOneWidget);
    expect(find.byTooltip('Share'), findsNothing);
  });

  testWidgets('Share sends the format and the filters in force', (
    tester,
  ) async {
    final shared = <(SavedReportQuery, String, ReportFormat)>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(gender: 2, level: 'AMMAR', search: 'sm'),
        share: (query, title, format) async =>
            shared.add((query, title, format)),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as Excel'));
    await tester.pumpAndSettle();

    expect(shared.single.$1, (
      reportKey: 'rooms',
      gender: 2,
      level: 'AMMAR',
      search: 'sm',
      country: null,
      city: null,
      from: null,
      to: null,
      opened: false,
    ));
    expect(shared.single.$2, 'Room use');
    expect(shared.single.$3, ReportFormat.xlsx);
  });

  testWidgets('a refused file shows the reason and keeps the rows', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        share: (_, _, _) async =>
            throw const ApiException('Too large to show.', 422),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as PDF'));
    await tester.pumpAndSettle();

    expect(find.text('Too large to show.'), findsOneWidget);
    expect(find.text('Chairs: 12'), findsOneWidget);
  });

  testWidgets('a refused list of rows shows the reason', (tester) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(),
        rows: (_) async => throw const ApiException('Class not found', 404),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Chairs: 12'));
    await tester.pumpAndSettle();

    expect(find.text('Class not found'), findsOneWidget);
    expect(find.text('Try again'), findsNothing);
  });

  for (final wide in [false, true]) {
    testWidgets('TC-REP-R4-03 picked dates are sent, to the rows and the file '
        'too (${wide ? 'wide' : 'narrow'})', (tester) async {
      if (wide) useDesktopWindow(tester);
      final asked = <SavedReportQuery>[];
      final opened = <SavedRowsQuery>[];
      final shared = <SavedReportQuery>[];
      await tester.pumpWidget(
        _wrap(
          (q) async => _report(
            // The server's days, which need not be the ones picked.
            period: SavedPeriod(
              from: q.from == null ? '2026-11-27' : '2026-12-01',
              to: q.to == null ? '2026-12-24' : '2026-12-10',
              canChange: true,
            ),
          ),
          asked: asked,
          rows: (q) async {
            opened.add(q);
            return _rows;
          },
          share: (query, _, _) async => shared.add(query),
          wide: wide,
        ),
      );
      await tester.pumpAndSettle();
      expect(asked.single.from, isNull);

      await tester.tap(find.text('27 Nov 2026 to 24 Dec 2026'));
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Switch to input'));
      await tester.pumpAndSettle();
      final fields = find.descendant(
        of: find.byType(DateRangePickerDialog),
        matching: find.byType(TextField),
      );
      await tester.enterText(fields.first, '12/01/2026');
      await tester.enterText(fields.last, '12/15/2026');
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();
      expect(asked.last.from, '2026-12-01');
      expect(asked.last.to, '2026-12-15');
      expect(find.text('1 Dec 2026 to 10 Dec 2026'), findsOneWidget);

      await tester.tap(find.byTooltip('Share'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Share as Excel'));
      await tester.pumpAndSettle();
      expect(
        (shared.single.from, shared.single.to),
        ('2026-12-01', '2026-12-10'),
      );

      await tester.tap(find.text(wide ? '12' : 'Chairs: 12'));
      await tester.pumpAndSettle();
      expect(
        (opened.single.from, opened.single.to),
        ('2026-12-01', '2026-12-10'),
      );
    });
  }

  testWidgets('TC-REP-R4-03 a fixed period is text, and is never sent', (
    tester,
  ) async {
    final opened = <SavedRowsQuery>[];
    final shared = <SavedReportQuery>[];
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(
          period: const SavedPeriod(
            from: '2026-12-13',
            to: '2026-12-19',
            canChange: false,
          ),
        ),
        rows: (q) async {
          opened.add(q);
          return _rows;
        },
        share: (query, _, _) async => shared.add(query),
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('13 Dec 2026 to 19 Dec 2026'), findsOneWidget);
    expect(find.byIcon(Icons.date_range), findsNothing);

    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as PDF'));
    await tester.pumpAndSettle();
    expect((shared.single.from, shared.single.to), (null, null));

    await tester.tap(find.text('Chairs: 12'));
    await tester.pumpAndSettle();
    expect((opened.single.from, opened.single.to), (null, null));
  });

  testWidgets('TC-REP-R4-03 refused dates can still be changed', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap((q) async {
        if (q.from != null) throw const ApiException('Too long.', 422);
        return _report(
          period: const SavedPeriod(
            from: '2026-11-27',
            to: '2026-12-24',
            canChange: true,
          ),
        );
      }),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.byIcon(Icons.date_range));
    await tester.pumpAndSettle();
    await tester.tap(find.byTooltip('Switch to input'));
    await tester.pumpAndSettle();
    final fields = find.descendant(
      of: find.byType(DateRangePickerDialog),
      matching: find.byType(TextField),
    );
    await tester.enterText(fields.first, '12/01/2026');
    await tester.enterText(fields.last, '12/15/2026');
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    expect(find.text('Too long.'), findsOneWidget);
    expect(find.text('1 Dec 2026 to 15 Dec 2026'), findsOneWidget);
  });

  for (final wide in [false, true]) {
    testWidgets('TC-REP-R45 country and city are offered, shown and sent, and '
        'a change of gender clears them (${wide ? 'wide' : 'narrow'})', (
      tester,
    ) async {
      if (wide) useDesktopWindow(tester);
      final asked = <SavedReportQuery>[];
      final opened = <SavedRowsQuery>[];
      final shared = <SavedReportQuery>[];
      await tester.pumpWidget(
        _wrap(
          (q) async => _report(
            gender: q.gender ?? 1,
            genders: const [1, 2],
            level: q.level,
            country: SavedChoice(
              value: q.country,
              choices: const ['India', 'Kenya'],
            ),
            city: SavedChoice(
              value: q.city,
              choices: const ['Mumbai', 'Nairobi'],
            ),
          ),
          asked: asked,
          rows: (q) async {
            opened.add(q);
            return _rows;
          },
          share: (query, _, _) async => shared.add(query),
          wide: wide,
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Country'), findsOneWidget);
      expect(find.text('City'), findsOneWidget);
      expect(find.text('Gents · All levels'), findsOneWidget);

      Future<void> choose(String label, String value) async {
        await tester.tap(
          find.widgetWithText(DropdownButtonFormField<String?>, label),
        );
        await tester.pumpAndSettle();
        await tester.tap(find.text(value).last);
        await tester.pumpAndSettle();
      }

      await choose('Country', 'India');
      await choose('City', 'Mumbai');
      expect((asked.last.country, asked.last.city), ('India', 'Mumbai'));
      expect(find.text('Gents · All levels · India · Mumbai'), findsOneWidget);

      await tester.tap(find.byTooltip('Share'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Share as Excel'));
      await tester.pumpAndSettle();
      expect((shared.single.country, shared.single.city), ('India', 'Mumbai'));

      await tester.tap(find.text('Ladies'));
      await tester.pumpAndSettle();
      expect((asked.last.country, asked.last.city), (null, null));
      expect(find.text('India'), findsNothing);
      expect(find.text('Mumbai'), findsNothing);
      expect(find.text('All'), findsNWidgets(3));

      await choose('City', 'Nairobi');
      await choose('City', 'All');
      expect(asked.last.city, isNull);
    });
  }

  for (final wide in [false, true]) {
    testWidgets('dates and a long finding are written out '
        '(${wide ? 'wide' : 'narrow'})', (tester) async {
      if (wide) {
        useDesktopWindow(tester);
      } else {
        tester.view.physicalSize = const Size(360, 800);
        tester.view.devicePixelRatio = 1;
        addTearDown(tester.view.reset);
      }
      const finding =
          'Arabic: not taught for 2 weeks; Aqaed: not taught for 3 weeks; '
          'Akhlaq: not taught for 4 weeks';
      await tester.pumpWidget(
        _wrap(
          (_) async => _report(
            columns: const [
              SavedColumn(
                key: 'a',
                label: 'Class',
                kind: SavedColumnKind.text,
                rule: null,
                opens: false,
              ),
              SavedColumn(
                key: 'b',
                label: 'Held on',
                kind: SavedColumnKind.date,
                rule: null,
                opens: false,
              ),
              SavedColumn(
                key: 'c',
                label: 'Finding',
                kind: SavedColumnKind.text,
                rule: null,
                opens: false,
              ),
            ],
            rows: const [
              SavedRow(id: 1, cells: ['SM2', '2026-12-03', finding]),
            ],
          ),
          wide: wide,
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text(wide ? '3 Dec 2026' : 'Held on: 3 Dec 2026'),
        findsOneWidget,
      );
      expect(find.text(wide ? finding : 'Finding: $finding'), findsOneWidget);
      expect(tester.takeException(), isNull);
      if (wide) {
        final table = tester.widget<DataTable>(find.byType(DataTable));
        expect(table.columns[1].numeric, isFalse);
      }
    });
  }

  testWidgets('an answer without the new fields shows none of them', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    expect(find.text('Country'), findsNothing);
    expect(find.text('City'), findsNothing);
    expect(find.byIcon(Icons.date_range), findsNothing);
    expect(find.text('Gents · All levels'), findsOneWidget);
    expect(find.text('Chairs: 12'), findsOneWidget);
  });

  testWidgets('another report starts with no filters of the last one', (
    tester,
  ) async {
    final asked = <SavedReportQuery>[];
    final router = GoRouter(
      initialLocation: '/rooms',
      routes: [
        GoRoute(
          path: '/:key',
          builder: (_, state) =>
              SavedReportScreen(reportKey: state.pathParameters['key']!),
        ),
      ],
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          permissionsProvider.overrideWith(
            (ref) => _FixedPermissions(const ['reports:read:all']),
          ),
          savedReportProvider.overrideWith((ref, query) {
            asked.add(query);
            return _report(level: query.level);
          }),
        ],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
    await _type(tester, 'sm');
    await _settle(tester);
    expect((asked.last.level, asked.last.search), ('BILAL', 'sm'));

    router.go('/chairs');
    await tester.pumpAndSettle();

    expect(asked.last.reportKey, 'chairs');
    expect((asked.last.level, asked.last.search), (null, ''));
    expect(find.text('sm'), findsNothing);
  });

  testWidgets('Refresh runs the report again on today\'s figures', (
    tester,
  ) async {
    var chairs = 12;
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(
          rows: [
            SavedRow(id: 7, cells: ['SM2', chairs, 33.3]),
          ],
        ),
      ),
    );
    await tester.pumpAndSettle();
    chairs = 13;

    await tester.tap(find.byTooltip('Refresh'));
    await tester.pumpAndSettle();

    expect(find.text('Chairs: 13'), findsOneWidget);
  });

  testWidgets('a latest query runs with its search and days, and shows the '
      'search', (tester) async {
    final asked = <SavedReportQuery>[];
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          permissionsProvider.overrideWith(
            (ref) => _FixedPermissions(const ['reports:read:all']),
          ),
          savedReportProvider.overrideWith((ref, query) {
            asked.add(query);
            return _report(search: query.search);
          }),
        ],
        child: MaterialApp(
          home: SavedReportScreen(
            reportKey: 'asked-13',
            search: 'sm',
            from: '2026-12-01',
            to: '2026-12-10',
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      (asked.single.search, asked.single.from, asked.single.to),
      ('sm', '2026-12-01', '2026-12-10'),
    );
    expect(find.widgetWithText(TextField, 'sm'), findsOneWidget);
  });

  testWidgets('TC-REP-R167-01 the first request says the page was opened, '
      'and none after a change', (tester) async {
    final asked = <SavedReportQuery>[];
    await tester.pumpWidget(
      _wrap((q) async => _report(level: q.level), asked: asked),
    );
    await tester.pumpAndSettle();
    expect(asked.single.opened, isTrue);

    await tester.tap(find.byTooltip('Refresh'));
    await tester.pumpAndSettle();
    expect(asked.last.opened, isTrue);

    // Typed and erased: nothing changed.
    await _type(tester, 's');
    await _type(tester, '');
    await _settle(tester);
    expect(asked.last.opened, isTrue);

    await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
    await tester.pumpAndSettle();
    expect((asked.last.level, asked.last.opened), ('BILAL', false));

    await tester.tap(find.widgetWithText(ChoiceChip, 'All'));
    await tester.pumpAndSettle();
    expect(asked.last.opened, isFalse);
  });

  testWidgets('TC-REP-R164-02 the filters of a run are asked for and shown', (
    tester,
  ) async {
    final asked = <SavedReportQuery>[];
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          permissionsProvider.overrideWith(
            (ref) => _FixedPermissions(const ['reports:read:all']),
          ),
          savedReportProvider.overrideWith((ref, query) {
            asked.add(query);
            return _report(
              gender: 2,
              genders: const [1, 2],
              level: query.level,
              country: const SavedChoice(value: 'India', choices: ['India']),
              city: const SavedChoice(value: 'Mumbai', choices: ['Mumbai']),
            );
          }),
        ],
        child: MaterialApp(
          home: SavedReportScreen(
            reportKey: 'rooms',
            gender: 2,
            level: 'BILAL',
            country: 'India',
            city: 'Mumbai',
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    final q = asked.single;
    expect(
      (q.gender, q.level, q.country, q.city, q.from, q.opened),
      (2, 'BILAL', 'India', 'Mumbai', null, true),
    );
    expect(find.text('Ladies · BILAL · India · Mumbai'), findsOneWidget);
  });

  testWidgets('a filter refused on opening can be cleared, and the report '
      'runs', (tester) async {
    final asked = <SavedReportQuery>[];
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          permissionsProvider.overrideWith(
            (ref) => _FixedPermissions(const ['reports:read:all']),
          ),
          savedReportProvider.overrideWith((ref, query) {
            asked.add(query);
            if (query.level != null) {
              throw const ApiException('There is no such level', 422);
            }
            return _report();
          }),
        ],
        child: MaterialApp(
          home: SavedReportScreen(
            reportKey: 'rooms',
            level: 'GONE',
            search: 'sm',
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('There is no such level'), findsOneWidget);

    await tester.tap(find.text('Clear the filters and run again'));
    await tester.pumpAndSettle();

    final q = asked.last;
    expect((q.level, q.search, q.opened), (null, '', true));
    expect(find.widgetWithText(TextField, 'sm'), findsNothing);
    expect(find.text('SM2'), findsOneWidget);
  });

  for (final may in [false, true]) {
    testWidgets('Share with staff is offered only with the permission to '
        'share: $may', (tester) async {
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            permissionsProvider.overrideWith(
              (ref) => _FixedPermissions([
                'reports:read:gender',
                if (may) 'saved-reports:create:all',
              ]),
            ),
            savedReportProvider.overrideWith(
              (ref, query) => _report(
                made: const SavedMade(
                  shared: false,
                  canChange: true,
                  canRemove: true,
                ),
              ),
            ),
          ],
          child: MaterialApp(home: SavedReportScreen(reportKey: 'made-1')),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byTooltip('More'));
      await tester.pumpAndSettle();

      expect(find.text('Change'), findsOneWidget);
      expect(
        find.text('Share with staff'),
        may ? findsOneWidget : findsNothing,
      );
    });
  }
}
