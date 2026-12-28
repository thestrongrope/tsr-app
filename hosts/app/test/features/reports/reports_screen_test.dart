import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/reports/screens/reports_screen.dart';
import 'package:the_strong_rope/features/reports/widgets/report_search.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/saved_reports/providers/saved_reports_provider.dart';

import '../../support/saved_report_list.dart';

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

/// The weekly check (458), in its order.
const _weekly = {
  'Forms not filled': '/admin/reports/saved/forms-not-filled',
  'Forms filled late': '/admin/reports/saved/forms-late',
  'Classes not held': '/admin/reports/saved/classes-not-held',
  'Subjects not taught': '/admin/reports/saved/subjects-not-taught',
  'Low attendance': '/admin/reports/saved/low-attendance',
  'Pending work (new)': '/admin/reports/saved/pending-work',
};

/// Tall enough that the list builds every entry.
void _tall(WidgetTester tester) {
  tester.view.physicalSize = const Size(800, 4000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
}

Widget _app({
  List<String> permissions = const ['reports:read:gender'],
  Future<List<SavedReportGroup>> Function()? list,
}) => ProviderScope(
  key: UniqueKey(),
  overrides: [
    permissionsProvider.overrideWith((ref) => _FixedPermissions(permissions)),
    savedReportListProvider.overrideWith(
      (ref) => list?.call() ?? Future.value(savedReportList()),
    ),
  ],
  child: MaterialApp.router(
    routerConfig: GoRouter(
      routes: [
        GoRoute(path: '/', builder: (_, _) => const ReportsScreen()),
        for (final path in [
          AppRoutes.adminConductionReport,
          '/admin/reports/saved/mcq-adherence',
          '/admin/reports/saved/brand-new',
          ..._weekly.values,
        ])
          GoRoute(path: path, builder: (_, _) => Text('opened $path')),
      ],
    ),
  ),
);

void main() {
  group('matchesSearch', () {
    test('an empty or blank query matches everything', () {
      expect(matchesSearch('', ['A1']), isTrue);
      expect(matchesSearch('   ', ['A1']), isTrue);
    });

    test('matches any field, ignoring case and surrounding spaces', () {
      expect(matchesSearch(' ammar ', ['A1', 'Teacher AMMAR']), isTrue);
      expect(matchesSearch('zzz', ['A1', 'Teacher']), isFalse);
    });
  });

  testWidgets('TC-REP-R44-01 the weekly check stands above the other reports, '
      'in its order, and each opens', (tester) async {
    _tall(tester);
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();

    double top(String title) => tester.getTopLeft(find.text(title)).dy;
    final order = ['Weekly check (new)', ..._weekly.keys, 'Conduction Report'];
    for (var i = 1; i < order.length; i++) {
      expect(top(order[i - 1]), lessThan(top(order[i])), reason: order[i]);
    }
    expect(
      tester.getSemantics(find.text('Weekly check (new)')),
      isSemantics(isHeader: true),
    );

    for (final entry in _weekly.entries) {
      await tester.tap(find.text(entry.key));
      await tester.pumpAndSettle();
      expect(find.text('opened ${entry.value}'), findsOneWidget);
      GoRouter.of(tester.element(find.text('opened ${entry.value}'))).pop();
      await tester.pumpAndSettle();
    }
  });

  testWidgets('TC-REP-R44-01 the search covers both groups', (tester) async {
    _tall(tester);
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'low attendance');
    await tester.pumpAndSettle();
    expect(find.text('Weekly check (new)'), findsOneWidget);
    expect(find.text('Low attendance'), findsWidgets);
    expect(find.text('Conduction Report'), findsNothing);

    await tester.enterText(find.byType(TextField), 'conduction report');
    await tester.pumpAndSettle();
    expect(find.text('Weekly check (new)'), findsNothing);
    expect(find.text('Conduction Report'), findsOneWidget);
    expect(find.text('No reports match your search.'), findsNothing);
  });

  testWidgets('TC-REP-R38-01 the old reports that stay are listed with their '
      'description, the replaced ones are not', (tester) async {
    _tall(tester);
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();

    for (final title in [
      'Conduction Report',
      'Student Performance',
      'Student Matrix',
      'TSR at a Glance',
      'Pending Work',
      'Class Sessions',
      'MCQ Summary',
    ]) {
      expect(find.text(title), findsOneWidget, reason: title);
    }
    expect(find.text('How each class did, week by week'), findsOneWidget);
    for (final title in [
      'Weekly Report',
      'Class Summary',
      'Subject Conduction',
      'MCQ Adherence',
      'Active Teachers',
    ]) {
      expect(find.text(title), findsNothing, reason: title);
    }
  });

  testWidgets('lists the Student Matrix for a holder of reports:read', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(800, 4000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();
    expect(find.text('Student Matrix'), findsOneWidget);
  });

  testWidgets('the Quran leaderboard shows only to someone who may read it', (
    tester,
  ) async {
    // Tall enough that the list builds every entry.
    tester.view.physicalSize = const Size(800, 4000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);

    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();
    expect(find.text('Quran Leaderboard'), findsNothing);

    await tester.pumpWidget(
      _app(
        permissions: const [
          'reports:read:gender',
          'quran-leaderboard:read:gender',
        ],
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('Quran Leaderboard'), findsOneWidget);
  });

  testWidgets('Registrations shows only to someone who may read them', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(800, 4000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);

    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();
    expect(find.text('Registrations'), findsNothing);

    await tester.pumpWidget(
      _app(
        permissions: const ['reports:read:gender', 'registrations:read:gender'],
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('Registrations'), findsOneWidget);
  });

  testWidgets('TC-REP-R49-04 a report this app never heard of is listed where '
      'the server puts it, and opens', (tester) async {
    _tall(tester);
    await tester.pumpWidget(
      _app(
        list: () async => savedReportList(
          more: [
            {
              'key': 'brand-new',
              'title': 'Brand new',
              'description': 'Something nobody asked before',
              'layout': 'table',
            },
          ],
        ),
      ),
    );
    await tester.pumpAndSettle();

    double top(String title) => tester.getTopLeft(find.text(title)).dy;
    final order = [
      'Pending work (new)',
      'Class reports (new)',
      'MCQ Adherence (new)',
      'Brand new',
      'Other reports',
      'Conduction Report',
    ];
    for (var i = 1; i < order.length; i++) {
      expect(top(order[i - 1]), lessThan(top(order[i])), reason: order[i]);
    }
    expect(find.text('Something nobody asked before'), findsOneWidget);

    await tester.tap(find.text('Brand new'));
    await tester.pumpAndSettle();
    expect(find.text('opened /admin/reports/saved/brand-new'), findsOneWidget);
  });

  testWidgets('TC-REP-R50-01 a report this app cannot draw is left out, and '
      'a group of only those too', (tester) async {
    _tall(tester);
    await tester.pumpWidget(
      _app(
        list: () async => SavedReportGroup.listFromJson({
          'groups': [
            {
              'title': 'Grids',
              'reports': [
                {
                  'key': 'grid',
                  'title': 'A grid',
                  'description': '',
                  'layout': 'grid',
                },
              ],
            },
            ...savedReportListBody()['groups'] as List,
          ],
        }),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('A grid'), findsNothing);
    expect(find.text('Grids'), findsNothing);
    expect(find.text('Low attendance'), findsOneWidget);
  });

  testWidgets('TC-REP-R49-05 without the list the other reports show, with '
      'the reason and a retry that works', (tester) async {
    _tall(tester);
    var asked = 0;
    await tester.pumpWidget(
      _app(
        list: () async =>
            asked++ == 0 ? throw Exception('down') : savedReportList(),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('The new reports could not be loaded.'), findsOneWidget);
    expect(find.text('Conduction Report'), findsOneWidget);
    expect(find.text('Weekly check (new)'), findsNothing);

    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();
    expect(find.text('Weekly check (new)'), findsOneWidget);
    expect(find.text('The new reports could not be loaded.'), findsNothing);
  });

  testWidgets('TC-REP-R49-05 while the list loads the other reports show, and '
      'a search does not say nothing matches', (tester) async {
    _tall(tester);
    final never = Completer<List<SavedReportGroup>>();
    await tester.pumpWidget(_app(list: () => never.future));
    await tester.pump();

    expect(find.text('Conduction Report'), findsOneWidget);
    expect(find.byType(LinearProgressIndicator), findsOneWidget);

    await tester.enterText(find.byType(TextField), 'low attendance');
    await tester.pump();
    expect(find.text('No reports match your search.'), findsNothing);
  });

  testWidgets('searching narrows the list by name or description', (
    tester,
  ) async {
    _tall(tester);
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'summary');
    await tester.pumpAndSettle();
    expect(find.text('MCQ Summary'), findsOneWidget);
    expect(find.text('Conduction Report'), findsNothing);

    // "did, week" is only in the conduction report's description.
    await tester.enterText(find.byType(TextField), 'did, week');
    await tester.pumpAndSettle();
    expect(find.text('Conduction Report'), findsOneWidget);
    expect(find.text('MCQ Summary'), findsNothing);
  });

  testWidgets('a search that matches nothing says so', (tester) async {
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'payroll');
    await tester.pumpAndSettle();

    expect(find.text('No reports match your search.'), findsOneWidget);
    expect(find.text('Conduction Report'), findsNothing);
  });

  testWidgets('tapping a report opens it', (tester) async {
    _tall(tester);
    await tester.pumpWidget(_app());
    await tester.pumpAndSettle();

    await tester.tap(find.text('Conduction Report'));
    await tester.pumpAndSettle();

    expect(
      find.text('opened ${AppRoutes.adminConductionReport}'),
      findsOneWidget,
    );
  });
}
