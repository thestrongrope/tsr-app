import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/reports/models/removed_registrations.dart';
import 'package:the_strong_rope/features/reports/models/unplaced_registrations.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/reports/screens/registrations_screen.dart';

// The categories of the Registrations page (issue 391): waiting, newly
// registered, removed from a class.

class _Permissions extends PermissionsNotifier {
  _Permissions() {
    state = PermissionsState(
      payload: PermissionsPayload(
        version: 4,
        permissions: const ['registrations:read:gender'],
        scopes: const PermissionScopes(gender: 1),
        issuedAt: '',
      ),
    );
  }
}

Map<String, dynamic> _person(
  int token, {
  Map<String, dynamic> more = const {},
}) => {
  'token': token,
  'name': 'Person $token',
  'email': 'p$token@example.test',
  'mobile': '+97150$token',
  'city': 'Pune',
  'country': 'India',
  'classCode': 'SM2',
  'teacherName': 'Teacher Ali',
  'joinedOn': '2025-04-01',
  'leftOn': '2025-06-11',
  'days': 71,
  'reason': 'moved away',
  'earlierClasses': <dynamic>[],
  ...more,
};

RemovedRegistrations _removed(
  List<Map<String, dynamic>> people, {
  bool complete = true,
}) => RemovedRegistrations.fromJson({
  'gender': 1,
  'complete': complete,
  'people': people,
});

UnplacedRegistrations _listed(
  List<(int, String)> people, {
  bool complete = true,
}) => UnplacedRegistrations.fromJson({
  'gender': 1,
  'complete': complete,
  'registrants': [
    for (final (token, name) in people)
      {
        'id': token,
        'token': token,
        'name': name,
        'status': 'Pending',
        'registeredOn': '2026-10-02',
      },
  ],
});

Widget _wrap({
  RemovedRegistrations? removed,
  UnplacedRegistrations? newly,
  Object? removedFails,
  ShareRegistrations? shareNewly,
  ShareRegistrations? shareRemoved,
}) => ProviderScope(
  key: UniqueKey(),
  overrides: [
    permissionsProvider.overrideWith((ref) => _Permissions()),
    registrationsProvider.overrideWith(
      (ref, gender) async => _listed([(1, 'Waiting Wali')]),
    ),
    newlyRegisteredProvider.overrideWith(
      (ref, gender) async => newly ?? _listed([(2, 'Newly Noor')]),
    ),
    removedRegistrationsProvider.overrideWith((ref, gender) async {
      if (removedFails != null) throw removedFails;
      return removed ?? _removed([_person(3)]);
    }),
    if (shareNewly != null)
      shareNewlyRegisteredProvider.overrideWithValue(shareNewly),
    if (shareRemoved != null)
      shareRemovedRegistrationsProvider.overrideWithValue(shareRemoved),
  ],
  child: const MaterialApp(home: Scaffold(body: RegistrationsScreen())),
);

Future<void> _show(WidgetTester tester, String category) async {
  await tester.tap(find.byKey(const Key('registration-category')));
  await tester.pumpAndSettle();
  await tester.tap(find.text(category).last);
  await tester.pumpAndSettle();
}

const _removedLabel = 'Removed from a class';
const _newlyLabel = 'Newly registered';

void _tall(WidgetTester tester) {
  tester.view.physicalSize = const Size(800, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
}

void main() {
  testWidgets('waiting is the default and each category loads its own list '
      '(TC-REGCAT-R1-01)', (tester) async {
    _tall(tester);
    await tester.pumpWidget(_wrap());
    await tester.pumpAndSettle();
    expect(find.text('Waiting list'), findsOneWidget);
    expect(find.text('Waiting Wali'), findsOneWidget);

    await _show(tester, _newlyLabel);
    expect(find.text('Newly Noor'), findsOneWidget);
    expect(find.text('1 newly registered'), findsOneWidget);
    expect(find.text('Waiting Wali'), findsNothing);
    expect(find.text('Place'), findsNothing);
    expect(find.text('Reject'), findsNothing);
    expect(find.text('Registered'), findsOneWidget);

    await _show(tester, _removedLabel);
    expect(find.text('Person 3'), findsOneWidget);
    expect(find.text('1 removed from a class'), findsOneWidget);
    expect(find.text('Registered'), findsNothing);
  });

  testWidgets('a removed person shows the class left, and contact details only '
      'in Details (TC-REGCAT-R3-01)', (tester) async {
    _tall(tester);
    await tester.pumpWidget(_wrap());
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);

    expect(find.text('Left SM2 · Teacher Ali'), findsOneWidget);
    expect(find.text('Joined 2025-04-01 · Left 2025-06-11'), findsOneWidget);
    expect(find.text('Time in class: 71 days'), findsOneWidget);
    expect(find.text('Reason: moved away'), findsOneWidget);
    expect(find.text('p3@example.test'), findsNothing);
    expect(find.textContaining('Earlier classes'), findsNothing);

    await tester.tap(find.text('Details'));
    await tester.pumpAndSettle();
    expect(find.text('p3@example.test'), findsOneWidget);
    expect(find.text('+971503'), findsOneWidget);
  });

  testWidgets('earlier classes come on request (TC-REGCAT-R4-01)', (
    tester,
  ) async {
    _tall(tester);
    final earlier = {
      'classCode': 'AB1',
      'teacherName': null,
      'joinedOn': '2024-01-01',
      'leftOn': '2024-01-02',
      'days': 1,
      'reason': null,
    };
    await tester.pumpWidget(
      _wrap(
        removed: _removed([
          _person(
            3,
            more: {
              'earlierClasses': [earlier],
            },
          ),
        ]),
      ),
    );
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);
    expect(find.textContaining('AB1'), findsNothing);

    await tester.tap(find.text('Earlier classes (1)'));
    await tester.pumpAndSettle();

    expect(find.text('Left AB1 · No teacher on record'), findsOneWidget);
    expect(find.text('Time in class: 1 day'), findsOneWidget);
    expect(find.text('Reason: Not recorded'), findsOneWidget);
  });

  testWidgets('an unrecorded joined date and class read as unknown '
      '(TC-REGCAT-R9-01)', (tester) async {
    await tester.pumpWidget(
      _wrap(
        removed: _removed([
          _person(3, more: {'joinedOn': null, 'days': null, 'classCode': null}),
        ]),
      ),
    );
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);

    expect(find.text('Left Unknown class · Teacher Ali'), findsOneWidget);
    expect(find.text('Joined Unknown · Left 2025-06-11'), findsOneWidget);
    expect(find.text('Time in class: Unknown'), findsOneWidget);
  });

  testWidgets('removed is searched by name, place or class code', (
    tester,
  ) async {
    _tall(tester);
    await tester.pumpWidget(
      _wrap(
        removed: _removed([
          _person(3),
          _person(4, more: {'classCode': 'MQ7'}),
        ]),
      ),
    );
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);

    await tester.enterText(find.byType(TextField), 'mq7');
    await tester.pumpAndSettle();
    expect(find.text('Person 4'), findsOneWidget);
    expect(find.text('Person 3'), findsNothing);
    expect(find.text('1 of 2 removed from a class'), findsOneWidget);

    await tester.enterText(find.byType(TextField), 'nobody');
    await tester.pumpAndSettle();
    expect(find.text('No one matches your search.'), findsOneWidget);
  });

  testWidgets('the file is of the category shown (TC-REGCAT-R11-01)', (
    tester,
  ) async {
    _tall(tester);
    final shared = <String>[];
    await tester.pumpWidget(
      _wrap(
        shareNewly: (_, format) async => shared.add('newly ${format.name}'),
        shareRemoved: (_, format) async => shared.add('removed ${format.name}'),
      ),
    );
    await tester.pumpAndSettle();

    for (final (category, format) in [
      (_newlyLabel, 'Share as Excel'),
      (_removedLabel, 'Share as PDF'),
    ]) {
      await _show(tester, category);
      await tester.tap(find.byTooltip('Share'));
      await tester.pumpAndSettle();
      await tester.tap(find.text(format));
      await tester.pumpAndSettle();
    }

    expect(shared, ['newly xlsx', 'removed pdf']);
  });

  testWidgets('a list too long for a PDF shows the server\'s words', (
    tester,
  ) async {
    const words = 'This list is too long for a PDF. Share it as Excel.';
    await tester.pumpWidget(
      _wrap(shareRemoved: (_, _) async => throw const ApiException(words, 422)),
    );
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);
    await tester.tap(find.byTooltip('Share'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Share as PDF'));
    await tester.pumpAndSettle();

    expect(find.text(words), findsOneWidget);
  });

  testWidgets('nobody, a failure and an incomplete list each say so', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap(removed: _removed([]), newly: _listed([])));
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);
    expect(find.text('Nobody has been removed from a class.'), findsOneWidget);
    expect(find.byTooltip('Share'), findsNothing);
    await _show(tester, _newlyLabel);
    expect(find.text('Nobody is newly registered.'), findsOneWidget);

    await tester.pumpWidget(_wrap(removedFails: Exception('boom')));
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);
    expect(find.text('The registrations could not be loaded.'), findsOneWidget);
    expect(find.text('Try again'), findsOneWidget);

    await tester.pumpWidget(
      _wrap(removed: _removed([_person(3)], complete: false)),
    );
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);
    expect(find.text('Showing the 5000 most recent only.'), findsOneWidget);
  });

  testWidgets('a long list shows 100 cards at a time (TC-REGCAT-CAP-01)', (
    tester,
  ) async {
    _tall(tester);
    await tester.pumpWidget(
      _wrap(removed: _removed([for (var i = 101; i <= 350; i++) _person(i)])),
    );
    await tester.pumpAndSettle();
    await _show(tester, _removedLabel);
    expect(find.text('250 removed from a class'), findsOneWidget);
    expect(find.byType(Card, skipOffstage: false), findsNWidgets(100));

    final more = find.text('Show more');
    await tester.scrollUntilVisible(
      more,
      2000,
      scrollable: find.byType(Scrollable).first,
      maxScrolls: 200,
    );
    await tester.tap(more);
    await tester.pumpAndSettle();
    expect(find.byType(Card, skipOffstage: false), findsNWidgets(200));
  });

  test('a body that is not the removed list is refused', () {
    expect(
      () => RemovedRegistrations.fromJson({'gender': 1}),
      throwsFormatException,
    );
    expect(() => RemovedRegistrations.fromJson('no'), throwsFormatException);
  });
}
