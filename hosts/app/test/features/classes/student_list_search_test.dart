import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/screens/class_manage_screen.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_students_tab.dart';
import 'package:the_strong_rope/features/reports/widgets/report_search.dart';

const _noMatch = 'No student matches your search.';

Map<String, dynamic> _payload() => {
  'class': {
    'id': 27,
    'code': 'AY-7',
    'name': 'Sulsi',
    'levelId': 4,
    'levelName': 'AMMAR',
    'gender': 1,
  },
  'can': {'update': true, 'enrol': true, 'transfer': true},
  'students': [
    {'token': 900101, 'name': 'Zaid Test'},
    {'token': 900202, 'name': 'Qasim Test'},
  ],
  'removedStudents': [
    {'token': 900303, 'name': 'Hadi Test'},
  ],
  'mcqStudents': [
    {'token': 900404, 'name': 'Jawad Test'},
  ],
  'transferHistory': [
    {
      'studentToken': 900505,
      'studentName': 'Sadiq Test',
      'fromClassCode': 'AY-7',
      'toClassCode': 'AY-8',
    },
  ],
};

class _Repository extends ClassManageRepository {
  @override
  Future<ClassManagePayload> getManage(int classId) async =>
      ClassManagePayload.fromJson(_payload());

  @override
  Future<TeacherRoster> getTeacherRoster(int classId) async =>
      const TeacherRoster(
        students: [
          ManagedStudent(token: 900101, name: 'Zaid Test'),
          ManagedStudent(token: 900202, name: 'Qasim Test'),
        ],
      );
}

Widget _host(Widget home) {
  final List<Override> overrides = [
    classManageRepositoryProvider.overrideWithValue(_Repository()),
  ];
  return ProviderScope(
    overrides: overrides,
    child: MaterialApp(home: home),
  );
}

Widget _tab() => Consumer(
  builder: (context, ref, _) =>
      ref.watch(classManageProvider(27)).payload == null
      ? const SizedBox()
      : const Scaffold(body: ManageStudentsTab(classId: 27)),
);

Future<void> _search(WidgetTester tester, String query) async {
  await tester.enterText(
    find.descendant(
      of: find.byType(ReportSearchField),
      matching: find.byType(TextField),
    ),
    query,
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('Class students: a name or a token narrows the list', (
    tester,
  ) async {
    await tester.pumpWidget(_host(const ClassRosterScreen(classId: 27)));
    await tester.pumpAndSettle();

    await _search(tester, 'qas');
    expect(find.text('Qasim Test'), findsOneWidget);
    expect(find.text('Zaid Test'), findsNothing);

    await _search(tester, '900101');
    expect(find.text('Zaid Test'), findsOneWidget);
    expect(find.text('Qasim Test'), findsNothing);

    await _search(tester, 'zzz');
    expect(find.text(_noMatch), findsOneWidget);
    expect(find.text('No students in this class.'), findsNothing);
  });

  testWidgets('Manage class, Students: every view is searched', (tester) async {
    tester.view.physicalSize = const Size(800, 1200);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(_host(_tab()));
    await tester.pumpAndSettle();

    await _search(tester, '900202');
    expect(find.text('Qasim Test'), findsOneWidget);
    expect(find.text('Zaid Test'), findsNothing);
    expect(find.text('Active (2)'), findsOneWidget);

    await tester.tap(find.text('Removed (1)'));
    await tester.pumpAndSettle();
    expect(find.text(_noMatch), findsOneWidget);
    expect(find.text('No removed students.'), findsNothing);

    await _search(tester, 'hadi');
    expect(find.text('Hadi Test'), findsOneWidget);

    await tester.tap(find.text('Quiz takers (1)'));
    await tester.pumpAndSettle();
    expect(find.text('Jawad Test'), findsNothing);
    expect(find.text(_noMatch), findsOneWidget);

    await tester.tap(find.text('Transfers'));
    await tester.pumpAndSettle();
    expect(find.text(_noMatch), findsOneWidget);
    await _search(tester, '900505');
    expect(find.text('Sadiq Test'), findsOneWidget);
  });

  testWidgets(
    'Manage class, Students fits a small phone with the keyboard up',
    (tester) async {
      tester.view.physicalSize = const Size(360, 640);
      tester.view.devicePixelRatio = 1;
      tester.view.viewInsets = const FakeViewPadding(bottom: 300);
      addTearDown(tester.view.reset);
      await tester.pumpWidget(
        _host(const ClassManageScreen(classId: 27, initialTab: 2)),
      );
      await tester.pumpAndSettle();

      expect(tester.takeException(), isNull);
      expect(find.byType(ReportSearchField), findsOneWidget);
    },
  );
}
