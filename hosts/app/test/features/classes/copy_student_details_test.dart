import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/screens/class_manage_screen.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';

const _ann = ManagedStudent(
  token: 900001,
  name: 'Ann Example',
  mobile: '+10000000001',
  email: 'ann@example.invalid',
);
const _bo = ManagedStudent(token: 900002, name: 'Bo Example');

class _FakeRepository extends ClassManageRepository {
  @override
  Future<TeacherRoster> getTeacherRoster(int classId) async =>
      const TeacherRoster(students: [_ann, _bo], canChangeStudents: false);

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
        'can': {'update': false, 'enrol': false},
        'students': [
          {
            'token': 900001,
            'name': 'Ann Example',
            'mobile': '+10000000001',
            'email': 'ann@example.invalid',
          },
          {'token': 900002, 'name': 'Bo Example'},
        ],
        'removedStudents': <dynamic>[],
        'mcqStudents': <dynamic>[],
        'transferHistory': null,
        'destinations': null,
      });
}

/// Captures what the app puts on the clipboard.
List<String> _mockClipboard(WidgetTester tester) {
  final copied = <String>[];
  tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
    SystemChannels.platform,
    (call) async {
      if (call.method == 'Clipboard.setData') {
        copied.add((call.arguments as Map)['text'] as String);
      }
      return null;
    },
  );
  addTearDown(
    () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      SystemChannels.platform,
      null,
    ),
  );
  return copied;
}

Future<void> _open(WidgetTester tester, Widget screen) async {
  await tester.pumpWidget(
    ProviderScope(
      retry: (_, _) => null,
      overrides: [
        classManageRepositoryProvider.overrideWithValue(_FakeRepository()),
      ],
      child: MaterialApp(home: screen),
    ),
  );
  await tester.pumpAndSettle();
}

Widget _manageTab() => Scaffold(
  body: Consumer(
    builder: (context, ref, _) =>
        ref.watch(classManageProvider(27)).payload == null
        ? const SizedBox()
        : const ManageStudentsTab(classId: 27),
  ),
);

/// Copy one student, copy all (issue 399): the roster a teacher sees and the
/// Students tab of a class's coordinator.
void main() {
  // The roster shows name and token only, so that is all it copies, even when
  // the API sent contact details (COPY-R3). The Students tab shows them.
  final screens = <String, (Widget Function(), String)>{
    'the roster': (
      () => const ClassRosterScreen(classId: 10),
      'Ann Example\t900001',
    ),
    'the Students tab': (
      _manageTab,
      'Ann Example\t900001\t+10000000001\tann@example.invalid',
    ),
  };

  for (final entry in screens.entries) {
    final (screen, annLine) = entry.value;
    group(entry.key, () {
      testWidgets('a row copies its own student and says so', (tester) async {
        final copied = _mockClipboard(tester);
        await _open(tester, screen());

        await tester.tap(find.byKey(const Key('copy-student-900001')));
        await tester.pump();

        expect(copied, [annLine]);
        expect(find.text('Copied 1 student'), findsOneWidget);
      });

      testWidgets('a row without contact copies name and token only', (
        tester,
      ) async {
        final copied = _mockClipboard(tester);
        await _open(tester, screen());

        await tester.tap(find.byKey(const Key('copy-student-900002')));
        await tester.pump();

        expect(copied, ['Bo Example\t900002']);
      });

      testWidgets('Copy all copies every student in order and counts them', (
        tester,
      ) async {
        final copied = _mockClipboard(tester);
        await _open(tester, screen());

        await tester.tap(find.byKey(const Key('copy-all-students')));
        await tester.pump();

        expect(copied, ['$annLine\nBo Example\t900002']);
        expect(find.text('Copied 2 students'), findsOneWidget);
      });
    });
  }
}
