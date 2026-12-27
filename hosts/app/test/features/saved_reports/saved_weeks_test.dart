import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/reports/widgets/weekly_grid.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/saved_reports/providers/saved_reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/screens/saved_report_screen.dart';

Map<String, dynamic> _column(String key, String label) => {
  'key': key,
  'label': label,
  'kind': 'text',
  'rule': null,
  'opens': false,
};

Map<String, dynamic> _week(String from, String to) => {
  ..._column(from, '$from to $to'),
  'kind': 'week',
  'from': from,
  'to': to,
};

/// The Weekly report as the server sends it: two weeks, two classes.
Map<String, dynamic> _body() => {
  'title': 'Weekly report',
  'scopeNote': 'Only the classes you may see',
  'filters': {
    'gender': {
      'value': 1,
      'choices': [1],
    },
    'level': {'value': null, 'choices': <String>[]},
    'search': null,
  },
  'columns': [
    _column('class', 'Class'),
    _column('level', 'Level'),
    _column('teacher', 'Teacher'),
    _week('2026-11-29', '2026-12-05'),
    _week('2026-12-06', '2026-12-12'),
  ],
  'rows': [
    {
      'id': 1,
      'cells': ['SM2', 'SALMAN', 'Teacher A', 2, 0],
    },
    {
      'id': 2,
      'cells': ['MK3', 'MIQDAD', null, 1, null],
    },
  ],
};

Future<void> _open(WidgetTester tester, {required bool wide}) async {
  tester.view.physicalSize = wide
      ? const Size(1280, 900)
      : const Size(400, 900);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(wide),
        savedReportProvider.overrideWith(
          (ref, query) async => SavedReport.fromJson(_body()),
        ),
      ],
      child: MaterialApp(home: SavedReportScreen(reportKey: 'weekly')),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  test(
    'TC-REP-R57-05 a report by weeks is listed, an unknown layout is not',
    () {
      Map<String, dynamic> entry(String layout) => {
        'key': layout,
        'title': layout,
        'description': '',
        'layout': layout,
      };
      final groups = SavedReportGroup.listFromJson({
        'groups': [
          {
            'title': 'Reports',
            'reports': [entry('weeks'), entry('globe')],
          },
        ],
      });

      expect(groups.single.reports.map((r) => r.key), ['weeks']);
    },
  );

  testWidgets('TC-REP-R57-06 a wide window shows every week in one grid', (
    tester,
  ) async {
    await _open(tester, wide: true);

    expect(find.byType(WeeklyGrid), findsOneWidget);
    expect(find.text('29 Nov'), findsOneWidget);
    expect(find.text('6 Dec'), findsOneWidget);
    expect(find.text('Nov-2026'), findsOneWidget);
    expect(
      find.bySemanticsLabel('SM2, Nov-2026 29 Nov: Conducted (2)'),
      findsOneWidget,
    );
    expect(
      find.bySemanticsLabel('SM2, Dec-2026 6 Dec: Not Conducted'),
      findsOneWidget,
    );
    expect(
      find.bySemanticsLabel('MK3, Dec-2026 6 Dec: Not filled'),
      findsOneWidget,
    );
  });

  testWidgets(
    'TC-REP-R57-06 a phone shows the last week, and the arrows step',
    (tester) async {
      await _open(tester, wide: false);

      expect(find.byType(WeeklyGrid), findsNothing);
      expect(find.text('6 Dec 2026 to 12 Dec 2026'), findsOneWidget);
      expect(find.text('SM2 · SALMAN'), findsOneWidget);
      expect(find.text('Teacher A'), findsOneWidget);
      expect(find.text('Not Conducted'), findsOneWidget);
      expect(find.text('Not filled'), findsOneWidget);

      await tester.tap(find.byTooltip('Previous week'));
      await tester.pumpAndSettle();

      expect(find.text('29 Nov 2026 to 5 Dec 2026'), findsOneWidget);
      expect(find.text('Conducted (2)'), findsOneWidget);
      expect(find.text('Conducted'), findsOneWidget);
      // The first week has none before it.
      final back = tester.widget<IconButton>(
        find.ancestor(
          of: find.byIcon(Icons.chevron_left),
          matching: find.byType(IconButton),
        ),
      );
      expect(back.onPressed, isNull);
    },
  );

  test('a week without its days is not a report', () {
    final body = _body();
    ((body['columns'] as List)[3] as Map).remove('to');

    expect(() => SavedReport.fromJson(body), throwsFormatException);
  });
}
