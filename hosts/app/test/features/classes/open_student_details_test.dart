import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/screens/class_manage_screen.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';

// A tap on a student row opens their card (issue 410), and Back returns to the
// list. The card route is outside the tab shell, as in the app.

const _ann = ManagedStudent(token: 900001, name: 'Ann Example');

class _FakeRepository extends ClassManageRepository {
  @override
  Future<TeacherRoster> getTeacherRoster(int classId) async =>
      const TeacherRoster(students: [_ann], canChangeStudents: false);

  @override
  Future<ClassManagePayload> getManage(int classId) async =>
      ClassManagePayload.fromJson({
        'class': {
          'id': 27,
          'code': 'AY-7',
          'name': 'Sulsi',
          'levelId': 4,
          'levelName': 'AMMAR',
          'gender': 1,
          'genderName': 'Gents',
          'teacher': 12757,
        },
        'tags': <dynamic>[],
        'schedules': <dynamic>[],
        'lookups': <String, dynamic>{},
        'can': {'update': true, 'enrol': false},
        'students': [
          {'token': 900001, 'name': 'Ann Example'},
        ],
        'removedStudents': <dynamic>[],
        'mcqStudents': <dynamic>[],
        'transferHistory': null,
        'destinations': null,
      });
}

Capabilities _holding(List<String> permissions, PermissionScopes scopes) =>
    Capabilities.of(
      payload: PermissionsPayload(
        version: 5,
        permissions: permissions,
        scopes: scopes,
        issuedAt: '',
        revision: '0123456789abcdef',
      ),
      classes: null,
    );

final _teacher = _holding(const [
  'class-students:update:taught',
], const PermissionScopes(taught: [27]));

Future<void> _open(
  WidgetTester tester,
  Widget list, {
  Capabilities? capabilities,
}) async {
  final router = GoRouter(
    initialLocation: '/list',
    routes: [
      GoRoute(
        path: '/students/:token',
        builder: (_, state) => Scaffold(
          appBar: AppBar(),
          body: Text('card ${state.pathParameters['token']}'),
        ),
      ),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => Scaffold(body: shell),
        branches: [
          StatefulShellBranch(
            routes: [GoRoute(path: '/list', builder: (_, _) => list)],
          ),
        ],
      ),
    ],
  );
  await tester.pumpWidget(
    ProviderScope(
      retry: (_, _) => null,
      overrides: [
        classManageRepositoryProvider.overrideWithValue(_FakeRepository()),
        capabilitiesProvider.overrideWithValue(capabilities ?? _teacher),
      ],
      child: MaterialApp.router(routerConfig: router),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _opensCardAndReturns(WidgetTester tester) async {
  await tester.tap(find.text('Ann Example'));
  await tester.pumpAndSettle();
  expect(tester.takeException(), isNull);
  expect(find.text('card 900001'), findsOneWidget);

  await tester.pageBack();
  await tester.pumpAndSettle();
  expect(find.text('card 900001'), findsNothing);
  expect(find.text('Ann Example'), findsOneWidget);
}

void main() {
  testWidgets('a row of Class students opens the card, and Back returns', (
    tester,
  ) async {
    await _open(tester, const ClassRosterScreen(classId: 27));

    await _opensCardAndReturns(tester);
  });

  testWidgets('a row of Manage class opens the card, and Back returns', (
    tester,
  ) async {
    await _open(
      tester,
      Consumer(
        builder: (context, ref, _) =>
            ref.watch(classManageProvider(27)).payload == null
            ? const SizedBox()
            : const Scaffold(body: ManageStudentsTab(classId: 27)),
      ),
    );

    await _opensCardAndReturns(tester);
  });

  testWidgets('a row does not open for someone the card is not for', (
    tester,
  ) async {
    await _open(
      tester,
      const ClassRosterScreen(classId: 27),
      capabilities: _holding(const [
        'class-students:read:own',
      ], const PermissionScopes(own: [27])),
    );

    await tester.tap(find.text('Ann Example'));
    await tester.pumpAndSettle();

    expect(find.text('card 900001'), findsNothing);
  });
}
