import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/utils/birth_year.dart';
import 'package:the_strong_rope/features/classes/utils/student_copy_text.dart';
import 'package:the_strong_rope/features/classes/widgets/bulk_add_students_dialog.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';

const _fieldKey = Key('student-birth-year');

Map<String, dynamic> _payload(Map<String, dynamic> student) => {
  'class': {
    'id': 27,
    'code': 'AY-7',
    'name': 'Sulsi',
    'levelName': 'AMMAR',
    'gender': 1,
    'genderName': 'Gents',
    'teacher': 12757,
  },
  'can': {'update': true},
  'students': [student],
};

class _FakeRepository extends ClassManageRepository {
  _FakeRepository(this.student);

  final Map<String, dynamic> student;
  final List<({int? year})?> saved = [];

  @override
  Future<ClassManagePayload> getManage(int classId) async =>
      ClassManagePayload.fromJson(_payload(student));

  @override
  Future<ManageRoster> updateStudent(
    int classId,
    int token, {
    required String name,
    required String email,
    required String mobile,
    required String notes,
    ({int? year})? birthYear,
  }) async {
    saved.add(birthYear);
    return ManageRoster.fromJson(_payload(student));
  }
}

class _RecordingApi implements ApiClient {
  final List<Map<String, dynamic>> bodies = [];

  @override
  Future<T> put<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    bodies.add(data as Map<String, dynamic>);
    return <String, dynamic>{} as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Map<String, dynamic> _extra({int? birthYear}) => {
  'token': 5001,
  'name': 'Extra Eve',
  'mobile': '+910000000001',
  'extraStudent': true,
  'birthYear': birthYear,
};

/// The row as a server from before #410 sends it: no `birthYear` key at all.
Map<String, dynamic> _fromOlderServer() => _extra()..remove('birthYear');

Future<_FakeRepository> _openTab(
  WidgetTester tester,
  Map<String, dynamic> student,
) async {
  final repository = _FakeRepository(student);
  await tester.pumpWidget(
    ProviderScope(
      retry: (_, _) => null,
      overrides: [classManageRepositoryProvider.overrideWithValue(repository)],
      child: MaterialApp(
        home: Scaffold(
          body: Consumer(
            builder: (context, ref, _) =>
                ref.watch(classManageProvider(27)).payload == null
                ? const SizedBox()
                : const ManageStudentsTab(classId: 27),
          ),
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  return repository;
}

Future<void> _openEdit(WidgetTester tester) async {
  await tester.tap(find.byType(PopupMenuButton<String>));
  await tester.pumpAndSettle();
  await tester.tap(find.text('Edit details'));
  await tester.pumpAndSettle();
}

Future<void> _save(WidgetTester tester) async {
  await tester.tap(find.text('Save'));
  await tester.pumpAndSettle();
}

/// The year of birth of an extra student (#410).
void main() {
  final thisYear = DateTime.now().year;

  test('the roster reads the year, and an older server without it', () {
    expect(ManagedStudent.fromJson(_extra(birthYear: 2014)).birthYear, 2014);
    expect(ManagedStudent.fromJson(_extra()).birthYear, isNull);
    expect(ManagedStudent.fromJson(_extra()).birthYearSupported, isTrue);
    expect(
      ManagedStudent.fromJson(_fromOlderServer()).birthYearSupported,
      isFalse,
    );
  });

  test('the latest year is the one in UTC, as the server counts it', () {
    final newYearsEve = DateTime.utc(2026, 12, 31, 23, 30);
    final newYearsDay = DateTime.utc(2027, 1, 1, 0, 30);

    // Local time: east of UTC the first is already 2027, west of it the second
    // is still 2026.
    expect(latestBirthYear(newYearsEve.toLocal()), 2026);
    expect(latestBirthYear(newYearsDay.toLocal()), 2027);
  });

  test('the age is approximate and counted from the year', () {
    expect(bornText(2014, 2026), 'Born 2014 (about 12)');
  });

  test('a year is optional, four digits and from 1900 to this year', () {
    for (final ok in ['', '1900', '2014', '2026']) {
      expect(birthYearError(ok, 2026), isNull, reason: ok);
    }
    for (final bad in ['1899', '2027', '14', 'abcd', '+2014', '2014.0']) {
      expect(
        birthYearError(bad, 2026),
        'Enter a year from 1900 to 2026',
        reason: bad,
      );
    }
  });

  test('the request leaves the key out, sends the year or clears it', () async {
    final api = _RecordingApi();
    final repository = ClassManageRepository(apiClient: api);
    for (final year in [null, (year: 2014), (year: null)]) {
      await repository.updateStudent(
        27,
        5001,
        name: 'n',
        email: '',
        mobile: '',
        notes: '',
        birthYear: year,
      );
    }

    expect(api.bodies[0].containsKey('birthYear'), isFalse);
    expect(api.bodies[1]['birthYear'], 2014);
    expect(api.bodies[2].containsKey('birthYear'), isTrue);
    expect(api.bodies[2]['birthYear'], isNull);
  });

  testWidgets('the list shows the year and age beside the contact line', (
    tester,
  ) async {
    await _openTab(tester, _extra(birthYear: 2014));

    expect(
      find.textContaining(
        '+910000000001 · Born 2014 (about ${thisYear - 2014})',
      ),
      findsOneWidget,
    );
  });

  testWidgets('an extra student is offered the field, and the year is saved', (
    tester,
  ) async {
    final repository = await _openTab(tester, _extra(birthYear: 2014));
    await _openEdit(tester);
    expect(find.widgetWithText(TextField, '2014'), findsOneWidget);

    await tester.enterText(find.byKey(_fieldKey), ' 2015 ');
    await _save(tester);

    expect(repository.saved, [(year: 2015)]);
  });

  testWidgets('an untouched year is not sent, so a stale screen cannot wipe '
      'one saved since', (tester) async {
    for (final stored in [null, 2014]) {
      final repository = await _openTab(tester, _extra(birthYear: stored));
      await _openEdit(tester);

      await tester.enterText(find.widgetWithText(TextField, 'Notes'), 'hello');
      await _save(tester);

      expect(repository.saved, [null], reason: 'stored=$stored');
      await tester.pumpWidget(const SizedBox());
    }
  });

  testWidgets('a server that does not know the year is offered no field', (
    tester,
  ) async {
    final repository = await _openTab(tester, _fromOlderServer());
    await _openEdit(tester);

    expect(find.byKey(_fieldKey), findsNothing);
    await _save(tester);

    expect(repository.saved, [null]);
  });

  testWidgets('on a small phone with the keyboard up, the year, its error and '
      'the buttons can be reached', (tester) async {
    tester.view.physicalSize = const Size(320, 568);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await _openTab(tester, _extra());
    await _openEdit(tester);
    tester.view.viewInsets = const FakeViewPadding(bottom: 260);
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.byKey(_fieldKey));
    await tester.pumpAndSettle();
    expect(find.byKey(_fieldKey).hitTestable(), findsOneWidget);
    await tester.enterText(find.byKey(_fieldKey), '1899');
    await tester.tap(find.text('Save').hitTestable());
    await tester.pumpAndSettle();

    final error = find.textContaining('Enter a year from 1900');
    await tester.ensureVisible(error);
    await tester.pumpAndSettle();
    expect(error.hitTestable(), findsOneWidget);
    expect(find.text('Cancel').hitTestable(), findsOneWidget);
    expect(find.text('Save').hitTestable(), findsOneWidget);
    for (final shown in [error, find.text('Save'), find.text('Cancel')]) {
      expect(tester.getRect(shown).bottom, lessThanOrEqualTo(568 - 260));
    }
  });

  testWidgets('an emptied field clears the year', (tester) async {
    final repository = await _openTab(tester, _extra(birthYear: 2014));
    await _openEdit(tester);

    await tester.enterText(find.byKey(_fieldKey), '');
    await _save(tester);

    expect(repository.saved, [(year: null)]);
  });

  testWidgets('a bad year keeps the dialog open and says why', (tester) async {
    final repository = await _openTab(tester, _extra());
    await _openEdit(tester);
    final thisYear = DateTime.now().toUtc().year;

    await tester.enterText(find.byKey(_fieldKey), '1899');
    await _save(tester);

    expect(find.text('Enter a year from 1900 to $thisYear'), findsOneWidget);
    expect(find.text('Edit student'), findsOneWidget);
    expect(repository.saved, isEmpty);
  });

  testWidgets('a member has no field and their save sends no year', (
    tester,
  ) async {
    final repository = await _openTab(tester, {
      'token': 5002,
      'name': 'Member Moe',
      'extraStudent': false,
    });
    await _openEdit(tester);

    expect(find.byKey(_fieldKey), findsNothing);
    await _save(tester);

    expect(repository.saved, [null]);
  });

  test('the copied details do not carry the year', () {
    final text = studentsCopyText([
      ManagedStudent.fromJson(_extra(birthYear: 2014)),
    ]);

    expect(text, isNot(contains('2014')));
  });

  testWidgets('the bulk dialog says a year may follow', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        home: BulkAddStudentsDialog(
          onSubmit: (_, _) => throw StateError('not sent'),
        ),
      ),
    );

    expect(find.textContaining('year of birth'), findsOneWidget);
    final field = tester.widget<TextField>(find.byType(TextField));
    expect(field.decoration!.hintText, contains('Bilal Hasan,, 2014'));
  });
}
