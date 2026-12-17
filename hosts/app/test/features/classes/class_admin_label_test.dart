import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';

/// The student list calls the member a "class admin", the word Home and the
/// guides use; it used to say "MCQ admin".
class _Repository extends ClassManageRepository {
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
          'teacher': 900001,
        },
        'tags': <dynamic>[],
        'schedules': <dynamic>[],
        'lookups': <String, dynamic>{},
        'can': {
          'update': false,
          'enrol': false,
          'setClassAdmin': true,
          'transfer': false,
          'link': false,
        },
        'students': [
          {'token': 900101, 'name': 'Demo Admin', 'mcqAdmin': true},
          {'token': 900102, 'name': 'Demo Student', 'mcqAdmin': false},
        ],
        'removedStudents': <dynamic>[],
        'mcqStudents': <dynamic>[],
        'transferHistory': null,
        'destinations': null,
      });
}

void main() {
  testWidgets('the student list says class admin, never MCQ admin', (
    tester,
  ) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          classManageRepositoryProvider.overrideWithValue(_Repository()),
        ],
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

    expect(find.byTooltip('Class admin'), findsOneWidget);

    await tester.tap(find.byType(PopupMenuButton<String>).first);
    await tester.pumpAndSettle();
    expect(find.text('Remove class admin'), findsOneWidget);
    await tester.tapAt(Offset.zero);
    await tester.pumpAndSettle();

    await tester.tap(find.byType(PopupMenuButton<String>).last);
    await tester.pumpAndSettle();
    expect(find.text('Make class admin'), findsOneWidget);
    expect(find.textContaining('MCQ admin'), findsNothing);
  });
}
