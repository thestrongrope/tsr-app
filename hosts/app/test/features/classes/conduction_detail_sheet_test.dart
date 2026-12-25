import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/widgets/conduction_detail_sheet.dart';

/// Issue 416: the session sheet can open on everyone, the present or the absent.
final _session = ConductionSession(
  id: 91,
  conductedOn: DateTime(2026, 10, 8),
  conducted: true,
  attendance: 2,
);

Future<void> _open(WidgetTester tester, AttendanceFilter? filter) async {
  tester.view.physicalSize = const Size(800, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        conductionSessionProvider((classId: 7, sessionId: 91)).overrideWith(
          (ref) async => const ConductionEditData(
            attendance: [
              ConductionStudent(token: 900001, name: 'One', present: true),
              ConductionStudent(token: 900002, name: 'Two', present: true),
              ConductionStudent(token: 900003, name: 'Three'),
            ],
          ),
        ),
      ],
      child: MaterialApp(
        home: Builder(
          builder: (context) => TextButton(
            onPressed: () => filter == null
                ? showConductionDetailSheet(
                    context,
                    classId: 7,
                    session: _session,
                  )
                : showConductionDetailSheet(
                    context,
                    classId: 7,
                    session: _session,
                    initialFilter: filter,
                  ),
            child: const Text('Open'),
          ),
        ),
      ),
    ),
  );
  await tester.tap(find.text('Open'));
  await tester.pumpAndSettle();
}

void main() {
  for (final (filter, shown, hidden) in const [
    (null, ['One', 'Two', 'Three'], <String>[]),
    (AttendanceFilter.all, ['One', 'Two', 'Three'], <String>[]),
    (AttendanceFilter.present, ['One', 'Two'], ['Three']),
    (AttendanceFilter.absent, ['Three'], ['One', 'Two']),
  ]) {
    testWidgets('opens on ${filter?.name ?? 'all by default'}', (tester) async {
      await _open(tester, filter);

      for (final name in shown) {
        expect(find.text(name), findsOneWidget, reason: name);
      }
      for (final name in hidden) {
        expect(find.text(name), findsNothing, reason: name);
      }
    });
  }
}
