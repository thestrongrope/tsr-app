import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/reports/screens/reports_screen.dart';
import 'package:the_strong_rope/features/saved_reports/models/report_draft.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/saved_reports/providers/report_make_provider.dart';
import 'package:the_strong_rope/features/saved_reports/providers/saved_reports_provider.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';
import 'package:the_strong_rope/features/saved_reports/screens/report_make_screen.dart';
import 'package:the_strong_rope/features/saved_reports/screens/saved_report_screen.dart';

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

final _figures = ReportFigures.fromJson({
  'fields': [
    for (final (key, label) in [
      ('class', 'Class'),
      ('level', 'Level'),
      ('teacher', 'Teacher'),
      ('city', 'City'),
    ])
      {'key': key, 'label': label, 'kind': 'text', 'rule': null},
  ],
  'groups': [
    {
      'title': 'In the period',
      'figures': [
        {'key': 'held', 'label': 'Held', 'kind': 'number', 'rule': 'Forms.'},
        {'key': 'attendance', 'label': 'Attendance', 'kind': 'percent'},
      ],
    },
  ],
  'groupings': ['teacher', 'level', 'city'],
  'places': ['level', 'country', 'city'],
  'days': [7, 28, 90, 365],
});

/// A report as the server answers it, with [made] for one someone made.
Map<String, dynamic> _answer({
  Map<String, dynamic>? made,
  bool copy = true,
}) => {
  'key': 'made-5',
  'version': 1,
  'title': 'Low attendance',
  'description': 'Made by Admin One',
  'scopeNote': 'Only the classes you may see. Only rows with Held at least 1',
  'filters': {
    'gender': {
      'value': 1,
      'choices': [1, 2],
    },
    'level': {
      'value': null,
      'choices': ['AMMAR', 'BILAL'],
    },
    'search': null,
    'country': {'value': null, 'choices': <String>[]},
    'city': {'value': null, 'choices': <String>[]},
    'period': {'from': '2026-11-30', 'to': '2026-12-27', 'canChange': true},
  },
  'columns': [
    {
      'key': 'class',
      'label': 'Class',
      'kind': 'text',
      'rule': null,
      'opens': false,
    },
  ],
  'rows': [
    {
      'id': 7,
      'cells': ['SM2'],
    },
  ],
  'made': ?made,
  'canCopy': copy,
};

class _Reports implements SavedReportsRepository {
  _Reports({this.made, this.start});

  Map<String, dynamic>? made;
  final ReportDraft? start;
  final calls = <String>[];
  Map<String, dynamic>? sent;
  Object? refuse;

  @override
  Future<ReportFigures> figures() async => _figures;

  @override
  Future<ReportDraft> definition(String key) async => start!;

  @override
  Future<SavedReport> preview(Map<String, dynamic> definition) async {
    if (definition.containsKey('title')) {
      calls.add('preview');
      sent = definition;
      if (refuse != null) throw refuse!;
    }
    return SavedReport.fromJson(_answer());
  }

  @override
  Future<String> save(Map<String, dynamic> definition, {String? key}) async {
    calls.add('save $key');
    sent = definition;
    if (refuse != null) throw refuse!;
    return key ?? 'made-5';
  }

  @override
  Future<void> setShared(String key, {required bool shared}) async {
    calls.add('share $key $shared');
    made = {...?made, 'shared': shared};
  }

  @override
  Future<void> remove(String key) async => calls.add('delete $key');

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Future<void> _pump(WidgetTester tester, Widget app) async {
  tester.view.physicalSize = const Size(1200, 4000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(app);
  await tester.pumpAndSettle();
}

Widget _app(
  _Reports reports, {
  String at = AppRoutes.adminMakeReport,
  List<String> permissions = const [
    'reports:read:all',
    'saved-reports:create:all',
  ],
}) => ProviderScope(
  overrides: [
    savedReportsRepositoryProvider.overrideWithValue(reports),
    permissionsProvider.overrideWith((ref) => _FixedPermissions(permissions)),
    savedReportListProvider.overrideWith(
      (ref) async => const <SavedReportGroup>[],
    ),
    savedReportProvider.overrideWith(
      (ref, query) async => SavedReport.fromJson(
        _answer(made: reports.made, copy: query.reportKey != 'conduction'),
      ),
    ),
  ],
  child: MaterialApp.router(
    routerConfig: GoRouter(
      initialLocation: at,
      routes: [
        GoRoute(
          path: AppRoutes.adminReports,
          builder: (_, _) => const ReportsScreen(),
        ),
        GoRoute(
          path: AppRoutes.adminMakeReport,
          builder: (_, state) => ReportMakeScreen(
            change: state.uri.queryParameters['change'],
            copy: state.uri.queryParameters['copy'],
          ),
        ),
        GoRoute(
          path: '${AppRoutes.adminSavedReports}/:key',
          builder: (_, state) =>
              SavedReportScreen(reportKey: state.pathParameters['key']!),
        ),
      ],
    ),
  ),
);

Finder _button(String label) => find.ancestor(
  of: find.text(label),
  matching: find.bySubtype<ButtonStyleButton>(),
);

bool _enabled(WidgetTester tester, String label) =>
    tester.widget<ButtonStyleButton>(_button(label)).enabled;

Future<void> _choose(WidgetTester tester, String field, String choice) async {
  await tester.tap(find.widgetWithText(InputDecorator, field).last);
  await tester.pumpAndSettle();
  await tester.tap(find.text(choice).last);
  await tester.pumpAndSettle();
}

void main() {
  group('the draft', () {
    test('a grouping leaves out the facts of a class, and its number of '
        'classes goes with it', () {
      const draft = ReportDraft(
        title: ' T ',
        columns: ['class', 'held'],
        conditions: [
          ReportCondition.figure('classes', 'atLeast', 2),
          ReportCondition.place('level', ['AMMAR']),
        ],
        groupBy: 'city',
        orderBy: 'classes',
      );

      final grouped = draft.toJson(_figures);
      final single = draft.copyWith(groupBy: () => null).toJson(_figures);

      expect(grouped['title'], 'T');
      expect(grouped['columns'], ['held']);
      expect(grouped['conditions'], hasLength(2));
      expect(grouped['orderBy'], 'classes');
      expect(single['columns'], ['class', 'held']);
      expect(single['conditions'], [
        {
          'field': 'level',
          'is': 'oneOf',
          'values': ['AMMAR'],
        },
      ]);
      expect(single['orderBy'], isNull);
    });

    test('what was saved comes back as it was', () {
      final definition = {
        'columns': ['class', 'held'],
        'conditions': [
          {
            'field': 'city',
            'is': 'oneOf',
            'values': ['Solo'],
          },
          {'field': 'attendance', 'is': 'atMost', 'value': 50},
        ],
        'groupBy': null,
        'orderBy': 'held',
        'descending': true,
        'gender': 2,
        'days': 90,
      };

      final draft = ReportDraft.fromJson({
        'title': 'Low',
        'definition': definition,
      });

      expect(draft.toJson(_figures), {'title': 'Low', ...definition});
      expect(draft.conditions.map((c) => c.inWords(_figures)), [
        'City is Solo',
        'Attendance at most 50%',
      ]);
    });

    test('a condition this app does not know is an error, never left out', () {
      expect(
        () => ReportDraft.fromJson({
          'title': 'Low',
          'definition': {
            'columns': ['class'],
            'conditions': [
              {'field': 'held', 'is': 'between', 'value': 1},
            ],
          },
        }),
        throwsFormatException,
      );
    });
  });

  testWidgets('TC-REP-R67-01 the maker chooses, sees the preview, and only '
      'then saves', (tester) async {
    final reports = _Reports();
    await _pump(tester, _app(reports));
    expect(_enabled(tester, 'Save'), isFalse);

    await tester.tap(find.widgetWithText(FilterChip, 'Teacher'));
    await tester.tap(find.widgetWithText(FilterChip, 'Held'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Add a condition'));
    await tester.pumpAndSettle();
    await _choose(tester, 'Only show where', 'Held');
    await tester.enterText(find.widgetWithText(TextField, 'Number'), '1');
    await tester.pumpAndSettle();
    await tester.tap(find.text('Add'));
    await tester.pumpAndSettle();
    expect(find.text('Held at least 1'), findsOneWidget);
    await _choose(tester, 'Order by', 'Held');
    await tester.tap(find.text('Highest or last first'));
    await _choose(tester, 'Period', 'The last 90 days');
    await tester.tap(_button('Preview'));
    await tester.pumpAndSettle();

    expect(reports.calls, ['preview']);
    expect(find.text('SM2'), findsOneWidget);
    expect(find.textContaining('Only rows with Held at least 1'), findsOne);

    await tester.enterText(find.widgetWithText(TextField, 'Title'), 'Held');
    await tester.pumpAndSettle();
    expect(find.text('SM2'), findsOneWidget);
    await tester.tap(_button('Save'));
    await tester.pumpAndSettle();

    expect(reports.calls, ['preview', 'save null']);
    expect(reports.sent, {
      'title': 'Held',
      'columns': ['class', 'level', 'held'],
      'conditions': [
        {'field': 'held', 'is': 'atLeast', 'value': 1},
      ],
      'groupBy': null,
      'orderBy': 'held',
      'descending': true,
      'gender': null,
      'days': 90,
    });
    expect(find.byType(SavedReportScreen), findsOneWidget);
  });

  testWidgets('a change takes the preview away: it is of what was chosen '
      'before', (tester) async {
    await _pump(tester, _app(_Reports()));
    await tester.tap(_button('Preview'));
    await tester.pumpAndSettle();
    expect(find.text('SM2'), findsOneWidget);

    await tester.tap(find.widgetWithText(FilterChip, 'Held'));
    await tester.pumpAndSettle();

    expect(find.text('SM2'), findsNothing);
  });

  testWidgets('a place is chosen from the names there are', (tester) async {
    final reports = _Reports();
    await _pump(tester, _app(reports));
    await tester.tap(find.text('Add a condition'));
    await tester.pumpAndSettle();
    await _choose(tester, 'Only show where', 'Level');
    await tester.tap(find.widgetWithText(CheckboxListTile, 'BILAL'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Add'));
    await tester.pumpAndSettle();
    expect(find.text('Level is BILAL'), findsOneWidget);

    await tester.tap(find.byTooltip('Remove this condition'));
    await tester.pumpAndSettle();
    expect(find.text('Level is BILAL'), findsNothing);
  });

  testWidgets('TC-REP-R23-01 the form asks for no names in the title', (
    tester,
  ) async {
    await _pump(tester, _app(_Reports()));

    expect(
      find.text('Please leave names of people out of the title.'),
      findsOneWidget,
    );
  });

  testWidgets('a refusal is shown in the server\'s words and nothing chosen is '
      'lost', (tester) async {
    final reports = _Reports()
      ..refuse = ApiException('You have 100 reports already.', 422);
    await _pump(tester, _app(reports));
    await tester.enterText(find.widgetWithText(TextField, 'Title'), 'Mine');
    await tester.pumpAndSettle();

    await tester.tap(_button('Save'));
    await tester.pumpAndSettle();

    expect(find.text('You have 100 reports already.'), findsOneWidget);
    expect(find.widgetWithText(TextField, 'Mine'), findsOneWidget);
    expect(_enabled(tester, 'Save'), isTrue);
  });

  testWidgets('a copy is a new report, and a figure that is gone can be '
      'removed', (tester) async {
    final reports = _Reports(
      start: const ReportDraft(title: 'Low', columns: ['class', 'oldFigure']),
    );
    await _pump(
      tester,
      _app(reports, at: AppRoutes.adminMakeReportPath(copy: 'made-5')),
    );
    expect(find.text('Copy of Low'), findsOneWidget);

    await tester.tap(find.byTooltip('Remove oldFigure'));
    await tester.pumpAndSettle();
    await tester.tap(_button('Save'));
    await tester.pumpAndSettle();

    expect(reports.calls, ['save null']);
    expect(reports.sent!['columns'], ['class']);
  });

  testWidgets('a change goes to the same report', (tester) async {
    final reports = _Reports(start: const ReportDraft(title: 'Low'));
    await _pump(
      tester,
      _app(reports, at: AppRoutes.adminMakeReportPath(change: 'made-5')),
    );
    await tester.tap(_button('Save'));
    await tester.pumpAndSettle();

    expect(reports.calls, ['save made-5']);
  });

  group('on the report', () {
    final page = AppRoutes.adminSavedReportPath('made-5');

    testWidgets('TC-REP-R69-01 and S7-01 the maker is named, and shares it '
        'after a question', (tester) async {
      final reports = _Reports(
        made: {
          'by': 'Admin One',
          'mine': true,
          'shared': false,
          'canChange': true,
          'canRemove': true,
        },
      );
      await _pump(tester, _app(reports, at: page));
      expect(find.text('Made by Admin One'), findsOneWidget);

      await tester.tap(find.byTooltip('More'));
      await tester.pumpAndSettle();
      expect(find.text('Change'), findsOneWidget);
      expect(find.text('Stop sharing'), findsNothing);
      await tester.tap(find.text('Share with staff'));
      await tester.pumpAndSettle();
      expect(reports.calls, isEmpty);
      await tester.tap(find.text('Share'));
      await tester.pumpAndSettle();

      expect(reports.calls, ['share made-5 true']);
      await tester.tap(find.byTooltip('More'));
      await tester.pumpAndSettle();
      expect(find.text('Stop sharing'), findsOneWidget);
    });

    testWidgets('a reader who may do nothing with it is offered nothing', (
      tester,
    ) async {
      final reports = _Reports(
        made: {
          'by': 'Admin One',
          'mine': false,
          'shared': true,
          'canChange': false,
          'canRemove': false,
        },
      );
      await _pump(
        tester,
        _app(reports, at: AppRoutes.adminSavedReportPath('conduction')),
      );

      expect(find.byTooltip('More'), findsNothing);
    });

    testWidgets('deleting asks first and goes back to the list', (
      tester,
    ) async {
      final reports = _Reports(
        made: {'shared': true, 'canChange': false, 'canRemove': true},
      );
      await _pump(tester, _app(reports, at: page));
      await tester.tap(find.byTooltip('More'));
      await tester.pumpAndSettle();
      expect(find.text('Change'), findsNothing);
      await tester.tap(find.text('Delete'));
      await tester.pumpAndSettle();
      expect(find.textContaining('for everyone'), findsOneWidget);
      await tester.tap(find.text('Delete').last);
      await tester.pumpAndSettle();

      expect(reports.calls, ['delete made-5']);
      expect(find.byType(ReportsScreen), findsOneWidget);
    });
  });

  testWidgets('only someone who may make reports is offered it', (
    tester,
  ) async {
    await _pump(tester, _app(_Reports(), at: AppRoutes.adminReports));
    expect(find.text('Make a report'), findsOneWidget);

    await tester.pumpWidget(const SizedBox());
    await _pump(
      tester,
      _app(
        _Reports(),
        at: AppRoutes.adminReports,
        permissions: const ['reports:read:all'],
      ),
    );
    expect(find.text('Make a report'), findsNothing);
  });
}
