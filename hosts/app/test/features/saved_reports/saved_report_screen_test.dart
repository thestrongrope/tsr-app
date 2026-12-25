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
}) => SavedReport(
  title: 'Room use',
  scopeNote: 'Covers only your rooms.',
  filters: SavedFilters(
    gender: gender,
    genderChoices: genders,
    level: level,
    levelChoices: const ['AMMAR', 'BILAL'],
    search: search,
  ),
  columns: _columns,
  rows: empty
      ? const []
      : const [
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
          builder: (_, _) => const SavedReportScreen(reportKey: 'rooms'),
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
    ));
    expect(find.text('SM2'), findsOneWidget);
    expect(find.text('Red chair'), findsOneWidget);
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
}
