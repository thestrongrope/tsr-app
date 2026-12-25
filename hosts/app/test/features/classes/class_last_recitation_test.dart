import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/providers.dart';
import 'package:the_strong_rope/features/classes/screens/class_dashboard_screen.dart';

/// VERSE-R1, R3, R4, R5: whoever may open the class's conduction form sees
/// where the recitation stopped, named; a class with none, or a student, sees
/// nothing in its place.
ClassModel _class({String role = 'conducting', LastRecitation? last}) =>
    ClassModel(
      id: 10,
      code: 'CLS-10',
      name: 'Fiqh Basics',
      level: 2,
      levelName: 'Level 2',
      gender: 1,
      status: 'A',
      role: role,
      lastRecitation: last,
    );

class _FixedPermissions extends PermissionsNotifier {
  _FixedPermissions(List<String> permissions) {
    state = PermissionsState(
      payload: PermissionsPayload(
        version: 4,
        permissions: permissions,
        scopes: const PermissionScopes(own: [10]),
        issuedAt: '',
      ),
    );
  }
}

class _FakeClassesNotifier extends StateNotifier<ClassesState>
    implements ClassesNotifier {
  _FakeClassesNotifier(super.state);

  @override
  Future<void> loadClasses({bool allowSaved = true}) async {}

  @override
  Future<void> refresh() async {}

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

const _mayConduct = ['sessions:create:own'];

Future<void> _pump(
  WidgetTester tester, {
  required ClassModel listed,
  required ClassModel detail,
  List<String> permissions = _mayConduct,
}) async {
  tester.view.physicalSize = const Size(800, 3000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        permissionsProvider.overrideWith(
          (ref) => _FixedPermissions(permissions),
        ),
        classesProvider.overrideWith(
          (ref) => _FakeClassesNotifier(ClassesState(classes: [listed])),
        ),
        classDetailProvider(10).overrideWith((ref) async => detail),
      ],
      child: MaterialApp(
        home: Scaffold(body: ClassDashboardContent(classModel: listed)),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  const last = LastRecitation(surah: 2, surahName: 'Al-Baqara', verse: 5);
  final line = find.byKey(const ValueKey('last-recitation'));

  testWidgets('a teacher sees the surah by name and the verse', (tester) async {
    // The list card carries none; the class detail does.
    await _pump(
      tester,
      listed: _class(),
      detail: _class(last: last),
    );

    expect(line, findsOneWidget);
    expect(tester.widget<Text>(line).data, 'Last recited: Al-Baqara, verse 5');
  });

  testWidgets('someone who may open the form but does not teach it sees it', (
    tester,
  ) async {
    await _pump(
      tester,
      listed: _class(role: 'managing'),
      detail: _class(role: 'managing', last: last),
    );

    expect(line, findsOneWidget);
  });

  testWidgets('a teacher of a class with no recorded surah sees nothing', (
    tester,
  ) async {
    await _pump(tester, listed: _class(), detail: _class());

    expect(line, findsNothing);
  });

  testWidgets('a student of the class sees nothing', (tester) async {
    await _pump(
      tester,
      listed: _class(role: 'attending'),
      detail: _class(role: 'attending', last: last),
      permissions: const ['classes:read:enrolled'],
    );

    expect(line, findsNothing);
  });

  testWidgets(
    'pulling down the page of an only class asks for the verse again',
    (tester) async {
      var detail = _class(last: last);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            permissionsProvider.overrideWith(
              (ref) => _FixedPermissions(_mayConduct),
            ),
            classesProvider.overrideWith(
              (ref) => _FakeClassesNotifier(ClassesState(classes: [_class()])),
            ),
            classDetailProvider(10).overrideWith((ref) async => detail),
          ],
          child: const MaterialApp(home: ClassDashboardScreen()),
        ),
      );
      await tester.pumpAndSettle();
      expect(
        tester.widget<Text>(line).data,
        'Last recited: Al-Baqara, verse 5',
      );

      detail = _class(
        last: const LastRecitation(surah: 2, surahName: 'Al-Baqara', verse: 9),
      );
      await tester.drag(
        find.byType(SingleChildScrollView).first,
        const Offset(0, 400),
      );
      await tester.pumpAndSettle();

      expect(
        tester.widget<Text>(line).data,
        'Last recited: Al-Baqara, verse 9',
      );
    },
  );

  test(
    'the surah number stands in for a missing name, and no verse is left out',
    () {
      expect(const LastRecitation(surah: 3).text, 'Last recited: Surah 3');
      expect(
        LastRecitation.fromJson({
          'surah': 3,
          'surahName': ' ',
          'verse': null,
        })!.text,
        'Last recited: Surah 3',
      );
      expect(LastRecitation.fromJson(null), isNull);
    },
  );
}
