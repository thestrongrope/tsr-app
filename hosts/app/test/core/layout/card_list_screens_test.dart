import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/admin/screens/admin_screen.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/providers/providers.dart';
import 'package:the_strong_rope/features/classes/screens/class_dashboard_screen.dart';
import 'package:the_strong_rope/features/reports/screens/reports_screen.dart';

// The card-list screens use the width of a wide window, and are unchanged in
// a narrow one or on a phone or a tablet (epic 271, LAYOUT-R5).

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

class _FakeClassesNotifier extends StateNotifier<ClassesState>
    implements ClassesNotifier {
  _FakeClassesNotifier(super.state);

  /// The screen asks to load classes on open; the state is already set.
  @override
  dynamic noSuchMethod(Invocation invocation) => Future<void>.value();
}

ClassModel _class(int id, String code) => ClassModel(
  id: id,
  code: code,
  name: 'Class $code',
  level: 3,
  levelName: 'MIQDAD',
  gender: 1,
  status: 'A',
  role: 'attending',
);

const _desktop = Size(1920, 1080);
const _narrow = Size(1199, 2000);

Future<void> _pump(
  WidgetTester tester,
  Widget screen, {
  required Size window,
  bool widePlatform = true,
}) async {
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
        permissionsProvider.overrideWith(
          (ref) => _FixedPermissions(const [
            'reports:read:gender',
            'feedback:review:all',
            'search-report:read:all',
          ]),
        ),
        classesProvider.overrideWith(
          (ref) => _FakeClassesNotifier(
            ClassesState(classes: [_class(1, 'STU1'), _class(2, 'STU2')]),
          ),
        ),
      ],
      child: MaterialApp.router(
        routerConfig: GoRouter(
          routes: [GoRoute(path: '/', builder: (_, _) => screen)],
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Offset _at(WidgetTester tester, String text) =>
    tester.getTopLeft(find.text(text));

/// [first] and [second] are side by side, [first] on the left.
void _expectSideBySide(WidgetTester tester, String first, String second) {
  expect(_at(tester, second).dy, _at(tester, first).dy);
  expect(_at(tester, second).dx, greaterThan(_at(tester, first).dx));
}

/// [second] is under [first], as in a phone's single column.
void _expectStacked(WidgetTester tester, String first, String second) {
  expect(_at(tester, second).dy, greaterThan(_at(tester, first).dy));
  expect(_at(tester, second).dx, _at(tester, first).dx);
}

void main() {
  group('Reports', () {
    const first = 'Conduction Report';
    const second = 'Student Performance';

    testWidgets('a wide window shows the reports in columns', (tester) async {
      await _pump(tester, const ReportsScreen(), window: _desktop);
      _expectSideBySide(tester, first, second);
    });

    testWidgets('a narrow window keeps one column', (tester) async {
      await _pump(tester, const ReportsScreen(), window: _narrow);
      _expectStacked(tester, first, second);
    });

    testWidgets('a tablet keeps one column at any width', (tester) async {
      await _pump(
        tester,
        const ReportsScreen(),
        window: _desktop,
        widePlatform: false,
      );
      _expectStacked(tester, first, second);
    });
  });

  group('Manage', () {
    const first = 'Feedback';
    const second = 'Search report';

    testWidgets('a wide window shows a group\'s tools in columns', (
      tester,
    ) async {
      await _pump(tester, const AdminScreen(), window: _desktop);
      _expectSideBySide(tester, first, second);
    });

    testWidgets('a narrow window keeps one column', (tester) async {
      await _pump(tester, const AdminScreen(), window: _narrow);
      _expectStacked(tester, first, second);
    });
  });

  group('My Classes', () {
    testWidgets('a wide window shows a group\'s classes in columns', (
      tester,
    ) async {
      await _pump(tester, const ClassDashboardScreen(), window: _desktop);
      _expectSideBySide(tester, 'STU1', 'STU2');
      expect(
        _at(tester, 'STU1').dx,
        lessThan(300),
        reason: 'the list is no longer held at the centred phone-width column',
      );
    });

    testWidgets('a narrow window keeps one column', (tester) async {
      await _pump(tester, const ClassDashboardScreen(), window: _narrow);
      _expectStacked(tester, 'STU1', 'STU2');
    });

    testWidgets('a search that leaves one class re-flows the list', (
      tester,
    ) async {
      await _pump(tester, const ClassDashboardScreen(), window: _desktop);

      await tester.enterText(find.byType(TextField), 'STU2');
      await tester.pumpAndSettle();

      expect(find.text('STU1'), findsNothing);
      expect(find.text('STU2'), findsWidgets, reason: 'the card and the field');
      expect(tester.takeException(), isNull);
    });
  });
}
