import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/widgets/conduction_attendance_sheet.dart';

/// ATT-R1..R4: the attendance sheet shows each student's token beside the
/// name, never a contact, and a tap on the row still marks present or absent.
Widget _sheet(
  List<ConductionStudent> students, {
  ValueChanged<List<ConductionStudent>>? onChanged,
}) {
  return MaterialApp(
    home: Scaffold(
      body: SingleChildScrollView(
        child: ConductionAttendanceSheet(
          students: students,
          extraStudents: const [],
          onStudentsChanged: onChanged ?? (_) {},
          onExtraStudentsChanged: (_) {},
        ),
      ),
    ),
  );
}

void main() {
  testWidgets('shows the token under each name, so same names differ', (
    tester,
  ) async {
    await tester.pumpWidget(
      _sheet(const [
        ConductionStudent(token: 900123, name: 'Ali Khan'),
        ConductionStudent(token: 900456, name: 'Ali Khan'),
      ]),
    );

    expect(find.text('Ali Khan'), findsNWidgets(2));
    expect(find.text('Token 900123'), findsOneWidget);
    expect(find.text('Token 900456'), findsOneWidget);
  });

  testWidgets('a tap on the row still toggles present', (tester) async {
    List<ConductionStudent>? changed;
    await tester.pumpWidget(
      _sheet(const [
        ConductionStudent(token: 900123, name: 'Ali Khan'),
      ], onChanged: (v) => changed = v),
    );

    await tester.tap(find.byIcon(Icons.close_rounded));
    await tester.pump();

    expect(changed, isNotNull);
    expect(changed!.single.present, isTrue);
  });

  testWidgets('a tap on the name marks the student present (ATT-R3)', (
    tester,
  ) async {
    List<ConductionStudent>? changed;
    await tester.pumpWidget(
      _sheet(const [
        ConductionStudent(token: 900123, name: 'Ali Khan'),
      ], onChanged: (v) => changed = v),
    );

    await tester.tap(find.text('Ali Khan'));
    await tester.pump();

    expect(changed, isNotNull);
    expect(changed!.single.present, isTrue);
  });

  testWidgets('a tap on the Para chip does not change present (ATT-R3)', (
    tester,
  ) async {
    List<ConductionStudent>? changed;
    await tester.pumpWidget(
      _sheet(const [
        ConductionStudent(token: 900123, name: 'Ali Khan', present: true),
      ], onChanged: (v) => changed = v),
    );

    await tester.tap(find.text('Para 0'));
    await tester.pumpAndSettle();

    expect(changed, isNull);
  });

  testWidgets('a tap on the row does nothing when the sheet is read-only', (
    tester,
  ) async {
    List<ConductionStudent>? changed;
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: SingleChildScrollView(
            child: ConductionAttendanceSheet(
              students: const [
                ConductionStudent(token: 900123, name: 'Ali Khan'),
              ],
              extraStudents: const [],
              enabled: false,
              onStudentsChanged: (v) => changed = v,
              onExtraStudentsChanged: (_) {},
            ),
          ),
        ),
      ),
    );

    await tester.tap(find.text('Ali Khan'));
    await tester.pump();

    expect(changed, isNull);
  });
}
