import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/reports/models/conduction_report.dart';
import 'package:the_strong_rope/features/reports/models/weekly_report.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/weekly_report_screen.dart';
import 'package:the_strong_rope/features/reports/widgets/month_range.dart';
import 'package:the_strong_rope/features/reports/widgets/weekly_grid.dart';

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

WeeklyCell _cell(WeekStatus status, [int sessions = 0]) =>
    WeeklyCell(status: status, sessions: sessions);

/// Two weeks in the past, so the screen opens on the last one.
WeeklyReport _report({List<WeeklyClass>? classes}) => WeeklyReport(
  gender: 1,
  from: '09-2026',
  to: '09-2026',
  levels: const ['AMMAR', 'BILAL'],
  weeks: const [
    WeeklyWeek(
      month: 'Sep-2026',
      label: 'Wk 1',
      from: '2026-08-30',
      to: '2026-09-05',
    ),
    WeeklyWeek(
      month: 'Sep-2026',
      label: 'Wk 2',
      from: '2026-09-06',
      to: '2026-09-12',
    ),
  ],
  classes:
      classes ??
      [
        WeeklyClass(
          classId: 7,
          level: 'AMMAR',
          className: 'A1',
          teacher: 'Teacher A1',
          weeks: [_cell(WeekStatus.held, 1), _cell(WeekStatus.held, 2)],
        ),
        WeeklyClass(
          classId: 8,
          level: 'BILAL',
          className: 'B1',
          teacher: 'Teacher B1',
          weeks: [_cell(WeekStatus.notHeld), _cell(WeekStatus.notFilled)],
        ),
      ],
);

/// Two weeks for each month of the range asked for. Their days are in the past,
/// so no week is the current one.
WeeklyReport _monthsReport(WeeklyQuery query) {
  final months = [
    for (final month in lastMonths(12).reversed)
      if (monthKey(month) >= monthKey(query.from!) &&
          monthKey(month) <= monthKey(query.to!))
        month,
  ];
  return WeeklyReport(
    gender: 1,
    from: query.from!,
    to: query.to!,
    levels: const ['AMMAR'],
    weeks: [
      for (final month in months)
        for (final label in ['Wk 1', 'Wk 2'])
          WeeklyWeek(
            month: month,
            label: label,
            from: '2020-01-05',
            to: '2020-01-11',
          ),
    ],
    classes: [
      WeeklyClass(
        classId: 7,
        level: 'AMMAR',
        className: 'A1',
        teacher: 'Teacher A1',
        weeks: [
          for (var i = 0; i < months.length * 2; i++) _cell(WeekStatus.held, 1),
        ],
      ),
    ],
  );
}

Widget _wrap(
  Future<WeeklyReport> Function(WeeklyQuery) load, {
  ShareWeekly? share,
  List<String> permissions = const ['reports:read:gender'],
  bool widePlatform = false,
}) {
  return ProviderScope(
    key: UniqueKey(),
    overrides: [
      wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      permissionsProvider.overrideWith((ref) => _FixedPermissions(permissions)),
      weeklyReportProvider.overrideWith((ref, query) => load(query)),
      if (share != null) shareWeeklyProvider.overrideWithValue(share),
    ],
    child: const MaterialApp(home: WeeklyReportScreen()),
  );
}

void main() {
  testWidgets('opens on the last week and shows each class\'s result', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    expect(find.text('Sep-2026 · Wk 2'), findsOneWidget);
    expect(find.text('Conducted (2)'), findsOneWidget);
    expect(find.text('Not filled'), findsOneWidget);
  });

  testWidgets('previous steps to the week before', (tester) async {
    await tester.pumpWidget(_wrap((_) async => _report()));
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Previous week'));
    await tester.pumpAndSettle();

    expect(find.text('Sep-2026 · Wk 1'), findsOneWidget);
    expect(find.text('Conducted'), findsOneWidget);
    expect(find.text('Not Conducted'), findsOneWidget);
    expect(
      tester
          .widget<IconButton>(
            find.widgetWithIcon(IconButton, Icons.chevron_left),
          )
          .onPressed,
      isNull,
      reason: 'nothing before the first week',
    );
  });

  group('choosing a month', () {
    final months = lastMonths(12);

    Future<void> choose(WidgetTester tester, String label, String month) async {
      await tester.tap(find.byKey(ValueKey('$label-${months.first}')));
      await tester.pumpAndSettle();
      await tester.tap(find.text(monthLabel(month)).last);
      await tester.pumpAndSettle();
    }

    testWidgets('From opens on the first week of that month', (tester) async {
      await tester.pumpWidget(_wrap((q) async => _monthsReport(q)));
      await tester.pumpAndSettle();
      expect(find.text('${months.first} · Wk 2'), findsOneWidget);

      await choose(tester, 'From', months[2]);

      expect(find.text('${months[2]} · Wk 1'), findsOneWidget);
    });

    testWidgets('the other gender opens on the same week', (tester) async {
      await tester.pumpWidget(
        _wrap((q) async => _monthsReport(q), permissions: ['reports:read:all']),
      );
      await tester.pumpAndSettle();
      await choose(tester, 'From', months[2]);

      await tester.tap(find.text('Ladies'));
      await tester.pumpAndSettle();

      expect(find.text('${months[2]} · Wk 1'), findsOneWidget);
    });

    testWidgets('To opens on the last week of a past month', (tester) async {
      await tester.pumpWidget(_wrap((q) async => _monthsReport(q)));
      await tester.pumpAndSettle();

      await choose(tester, 'To', months[2]);

      expect(find.text('${months[2]} · Wk 2'), findsOneWidget);
    });

    testWidgets('From back to this month opens on its latest week', (
      tester,
    ) async {
      // Tall enough for the whole month menu, so no month is scrolled away.
      tester.view.physicalSize = const Size(800, 1200);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(_wrap((q) async => _monthsReport(q)));
      await tester.pumpAndSettle();
      await choose(tester, 'From', months[2]);

      await tester.tap(find.byKey(ValueKey('From-${months[2]}')));
      await tester.pumpAndSettle();
      await tester.tap(find.text(monthLabel(months.first)).last);
      await tester.pumpAndSettle();

      expect(find.text('${months.first} · Wk 2'), findsOneWidget);
    });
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

  testWidgets('a range with no sessions says so', (tester) async {
    await tester.pumpWidget(
      _wrap(
        (_) async => _report(
          classes: [
            WeeklyClass(
              classId: 7,
              level: 'AMMAR',
              className: 'A1',
              teacher: '',
              weeks: [_cell(WeekStatus.notFilled), _cell(WeekStatus.notFilled)],
            ),
          ],
        ),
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

    expect(find.text('Sep-2026 · Wk 2'), findsOneWidget);
    expect(requests, 2);
  });

  testWidgets(
    'choosing From asks for the range; To earlier than From pulls From along',
    (tester) async {
      // Tall enough for the open menu to build all twelve months.
      tester.view.physicalSize = const Size(800, 2400);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final queries = <WeeklyQuery>[];
      await tester.pumpWidget(
        _wrap((query) async {
          queries.add(query);
          return _report();
        }),
      );
      await tester.pumpAndSettle();
      final current = queries.single.from!;
      expect(queries.single.to, current);

      final now = DateTime.now();
      final oldest = DateTime(now.year, now.month - 11);
      const names = [
        'Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun',
        'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec', //
      ];
      final oldestLabel = '${names[oldest.month - 1]} ${oldest.year}';

      Future<void> pick(String field) async {
        await tester.tap(
          find.widgetWithText(DropdownButtonFormField<String>, field),
        );
        await tester.pumpAndSettle();
        await tester.tap(find.text(oldestLabel).last);
        await tester.pumpAndSettle();
      }

      await pick('From');
      expect(queries.last.from, isNot(current));
      expect(queries.last.to, current);

      await pick('To');
      expect(
        queries.last.to,
        queries.last.from,
        reason: 'From cannot be after To',
      );
    },
  );

  testWidgets('Share as Excel sends the months and level on screen', (
    tester,
  ) async {
    final shared = <(WeeklyQuery, String?, ReportFormat)>[];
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
    expect(query.from, query.to);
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
    expect(find.text('Sep-2026 · Wk 2'), findsOneWidget);
    final menu = tester.widget<PopupMenuButton<ReportFormat>>(
      find.byType(PopupMenuButton<ReportFormat>),
    );
    expect(menu.enabled, isTrue);
  });

  testWidgets('there is nothing to share while the report is loading', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap((_) => Completer<WeeklyReport>().future));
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
    expect(find.text('Sep-2026 · Wk 2'), findsOneWidget, reason: 'week stays');

    await tester.enterText(find.byType(TextField), 'nobody');
    await tester.pumpAndSettle();
    expect(find.text('No classes match your search.'), findsOneWidget);
  });

  testWidgets('TC-WEEKLY-R5-01 the table shows the classes the one-week view '
      'shows for the same months, level, search and gender', (tester) async {
    final months = lastMonths(12);
    // A class for each level, and one more only when an older month is asked.
    Future<WeeklyReport> load(WeeklyQuery query) async {
      final g = query.gender == 2 ? 'L' : 'G';
      WeeklyClass of(int id, String level, String teacher) => WeeklyClass(
        classId: id,
        level: level,
        className: 'CR-$g-$id',
        teacher: teacher,
        weeks: [_cell(WeekStatus.held, 1), _cell(WeekStatus.held, 1)],
      );
      return _report(
        classes: [
          of(101, 'AMMAR', 'Teacher One'),
          of(102, 'BILAL', 'Teacher Two'),
          of(103, 'BILAL', 'Teacher Three'),
          if (query.from != months.first) of(104, 'BILAL', 'Teacher Two'),
        ],
      );
    }

    /// The classes on screen after each choice.
    Future<List<Set<String>>> choices({required bool wide}) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(
        _wrap(load, permissions: ['reports:read:all'], widePlatform: wide),
      );
      await tester.pumpAndSettle();
      expect(find.byType(WeeklyGrid), wide ? findsOneWidget : findsNothing);
      final shown = <Set<String>>[];
      Future<void> record() async {
        await tester.pumpAndSettle();
        shown.add({
          for (final text in tester.widgetList<Text>(
            find.textContaining(RegExp(r'^CR-')),
          ))
            text.data!.split(' ').first,
        });
      }

      await record();
      await tester.tap(find.byKey(ValueKey('From-${months.first}')));
      await tester.pumpAndSettle();
      await tester.tap(find.text(monthLabel(months[2])).last);
      await record();
      await tester.tap(find.widgetWithText(ChoiceChip, 'BILAL'));
      await record();
      await tester.enterText(find.byType(TextField), 'teacher two');
      await record();
      await tester.tap(find.text('Ladies'));
      await record();
      return shown;
    }

    final table = await choices(wide: true);
    expect(table, [
      {'CR-G-101', 'CR-G-102', 'CR-G-103'},
      {'CR-G-101', 'CR-G-102', 'CR-G-103', 'CR-G-104'},
      {'CR-G-102', 'CR-G-103', 'CR-G-104'},
      {'CR-G-102', 'CR-G-104'},
      {'CR-L-102', 'CR-L-104'},
    ]);
    expect(await choices(wide: false), table);
  });

  testWidgets('TC-WEEKLY-R6-01 a phone and a web window under 1200 wide show '
      'the week stepper and cards, and no table', (tester) async {
    for (final (size, web) in const [
      (Size(402, 874), false),
      (Size(1199, 900), true),
    ]) {
      tester.view.physicalSize = size;
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(_wrap((_) async => _report(), widePlatform: web));
      await tester.pumpAndSettle();

      expect(find.byType(WeeklyGrid), findsNothing);
      expect(find.byTooltip('Previous week'), findsOneWidget);
      expect(find.text('A1 · AMMAR'), findsOneWidget);
      expect(find.text('Conducted (2)'), findsOneWidget);
    }
  });

  group('on a wide window', () {
    testWidgets('the table takes the place of the week stepper and cards', (
      tester,
    ) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(
        _wrap((_) async => _report(), widePlatform: true),
      );
      await tester.pumpAndSettle();

      expect(find.byType(WeeklyGrid), findsOneWidget);
      expect(find.byTooltip('Previous week'), findsNothing);
      expect(find.byType(Card), findsNothing);
      expect(find.widgetWithText(ChoiceChip, 'BILAL'), findsOneWidget);
    });

    testWidgets('a tablet keeps the classes in one column', (tester) async {
      useDesktopWindow(tester);
      await tester.pumpWidget(_wrap((_) async => _report()));
      await tester.pumpAndSettle();

      expectStacked(tester, find.text('A1 · AMMAR'), find.text('B1 · BILAL'));
    });
  });
}
