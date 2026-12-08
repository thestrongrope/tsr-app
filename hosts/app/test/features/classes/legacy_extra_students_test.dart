import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';

Map<String, dynamic> _payload({
  Object? extraStudents = _absent,
  bool update = true,
  List<String> students = const [],
}) => {
  'class': {
    'id': 27,
    'code': 'AY-7',
    'name': 'Sulsi',
    'levelId': 4,
    'levelName': 'AMMAR',
    'gender': 1,
    'genderName': 'Gents',
    'teacher': 12757,
    if (extraStudents != _absent) 'extraStudents': extraStudents,
  },
  'tags': <dynamic>[],
  'schedules': <dynamic>[],
  'lookups': <String, dynamic>{},
  'can': {
    'update': update,
    'enrol': false,
    'setClassAdmin': false,
    'transfer': false,
  },
  'students': [
    for (var i = 0; i < students.length; i++)
      {'token': 500 + i, 'name': students[i], 'email': 'a$i@example.invalid'},
  ],
  'removedStudents': <dynamic>[],
  'mcqStudents': <dynamic>[],
  'transferHistory': null,
  'destinations': null,
};

const _absent = Object();

const _legacy = 'Extra One\nExtra Two, 0000000000\n\n  \nExtra Three';

/// Serves the class with its legacy text until a migration succeeds, then
/// without it and with the new students, as the server would.
class _FakeRepository extends ClassManageRepository {
  _FakeRepository({this.answer, this.update = true, this.text = _legacy});

  /// What the migration answers; an [Exception] is thrown.
  final Object? answer;
  final bool update;
  final String? text;
  var reads = 0;
  final migrated = <int>[];
  var _done = false;

  @override
  Future<ClassManagePayload> getManage(int classId) async {
    reads++;
    return ClassManagePayload.fromJson(
      _payload(
        extraStudents: _done ? null : text,
        update: update,
        students: _done ? const ['Extra One', 'Extra Two'] : const [],
      ),
    );
  }

  @override
  Future<ExtraStudentsMigration> migrateExtraStudents(int classId) async {
    migrated.add(classId);
    final result = answer;
    if (result is Exception) throw result;
    final migration = result as ExtraStudentsMigration;
    _done = migration.success;
    return migration;
  }
}

Future<void> _open(WidgetTester tester, ClassManageRepository repo) async {
  await tester.pumpWidget(
    ProviderScope(
      overrides: [classManageRepositoryProvider.overrideWithValue(repo)],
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
}

const _panelTitle = 'Legacy Extra Students (Readonly)';

class _RecordingApi implements ApiClient {
  String? path;
  dynamic body;

  @override
  Future<T> post<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    this.path = path;
    body = data;
    return <String, dynamic>{'success': true, 'message': 'Done'} as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  group('reading the legacy text', () {
    test('an older server sends no field: there is none', () {
      final c = ClassManagePayload.fromJson(_payload()).classInfo;
      expect(c.extraStudents, isNull);
      expect(c.legacyExtraStudentCount, 0);
    });

    test('null and blank text are none', () {
      for (final blank in [null, '', '  \n \r\n']) {
        final c = ClassManagePayload.fromJson(
          _payload(extraStudents: blank),
        ).classInfo;
        expect(c.extraStudents, isNull, reason: '$blank');
        expect(c.legacyExtraStudentCount, 0);
      }
    });

    test('the count is the lines that are not blank, as the web counts', () {
      final c = ClassManagePayload.fromJson(
        _payload(extraStudents: _legacy),
      ).classInfo;
      expect(c.extraStudents, _legacy);
      expect(c.legacyExtraStudentCount, 3);
    });
  });

  test('the migration posts an empty JSON body to the class', () async {
    final api = _RecordingApi();

    final result = await ClassManageRepository(
      apiClient: api,
    ).migrateExtraStudents(27);

    expect(api.path, '/classes/27/extra-students/migrate');
    expect(api.body, <String, dynamic>{});
    expect(result.success, isTrue);
    expect(result.message, 'Done');
  });

  group('the panel', () {
    testWidgets('is hidden when the class has no legacy text', (tester) async {
      await _open(tester, _FakeRepository(text: null));
      expect(find.text(_panelTitle), findsNothing);
    });

    testWidgets('is hidden when the text is blank', (tester) async {
      await _open(tester, _FakeRepository(text: '  \n'));
      expect(find.text(_panelTitle), findsNothing);
    });

    testWidgets('is hidden from someone who may not update the class', (
      tester,
    ) async {
      await _open(tester, _FakeRepository(update: false));
      expect(find.text(_panelTitle), findsNothing);
    });

    testWidgets('shows the text read-only, the count and the button', (
      tester,
    ) async {
      await _open(tester, _FakeRepository());

      expect(find.text(_panelTitle), findsOneWidget);
      expect(find.text('3'), findsOneWidget);
      expect(find.text(_legacy), findsOneWidget);
      expect(find.text('Migrate Students'), findsOneWidget);
    });
  });

  group('migrating', () {
    testWidgets('Cancel on the confirmation sends nothing', (tester) async {
      final repo = _FakeRepository();
      await _open(tester, repo);

      await tester.tap(find.text('Migrate Students'));
      await tester.pumpAndSettle();
      expect(
        find.textContaining('migrate 3 legacy student(s)'),
        findsOneWidget,
      );
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();

      expect(repo.migrated, isEmpty);
      expect(find.text(_panelTitle), findsOneWidget);
    });

    testWidgets('confirming migrates once, shows the message and reloads', (
      tester,
    ) async {
      final repo = _FakeRepository(
        answer: const ExtraStudentsMigration(
          success: true,
          message: 'Successfully migrated 2 student(s) with 0 attendance',
        ),
      );
      await _open(tester, repo);
      expect(repo.reads, 1);

      await tester.tap(find.text('Migrate Students'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Migrate'));
      await tester.pumpAndSettle();

      expect(repo.migrated, [27]);
      expect(repo.reads, 2);
      expect(
        find.text('Successfully migrated 2 student(s) with 0 attendance'),
        findsOneWidget,
      );
      expect(find.text(_panelTitle), findsNothing);
      expect(find.text('Active (2)'), findsOneWidget);
    });

    testWidgets('success false is shown as an error and the panel stays', (
      tester,
    ) async {
      final repo = _FakeRepository(
        answer: const ExtraStudentsMigration(
          success: false,
          message: 'No students migrated: No extra students to migrate',
        ),
      );
      await _open(tester, repo);

      await tester.tap(find.text('Migrate Students'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Migrate'));
      await tester.pumpAndSettle();

      expect(
        find.text('No students migrated: No extra students to migrate'),
        findsOneWidget,
      );
      expect(find.text(_panelTitle), findsOneWidget);
      expect(repo.reads, 1, reason: 'nothing changed, so nothing to reload');
    });

    testWidgets('a refusal from the server shows its detail', (tester) async {
      final repo = _FakeRepository(
        answer: const ApiException(
          'You do not have permission to manage this class',
          403,
        ),
      );
      await _open(tester, repo);

      await tester.tap(find.text('Migrate Students'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Migrate'));
      await tester.pumpAndSettle();

      expect(
        find.textContaining('permission to manage this class'),
        findsOneWidget,
      );
      expect(find.text(_panelTitle), findsOneWidget);
    });
  });
}
