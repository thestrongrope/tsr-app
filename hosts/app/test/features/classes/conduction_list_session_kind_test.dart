import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/classes/screens/conduction_list_screen.dart';
import 'package:the_strong_rope/features/classes/services/conduction_queue_store.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';

/// Issue 385: the session list shows how each conducted session met.
const _classId = 42;

class _MemoryStore extends ConductionQueueStore {
  @override
  List<QueuedConduction> read(int token) => const [];

  @override
  Future<void> write(int token, List<QueuedConduction> items) async {}
}

ConductionSession _session(int id, int day, {String? kind, bool held = true}) =>
    ConductionSession(
      id: id,
      conductedOn: DateTime(2026, 10, day),
      conducted: held,
      duration: 30,
      attendance: 2,
      sessionKind: kind,
      nonConductionReason: held ? null : 'Rain',
    );

Future<void> _pump(
  WidgetTester tester,
  List<ConductionSession> sessions, {
  int totalRecords = 0,
  int conductedRecords = 0,
}) async {
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        recentActionsMemberProvider.overrideWithValue(100),
        conductionQueueStoreProvider.overrideWithValue(_MemoryStore()),
        conductionSessionsProvider(_classId).overrideWith(
          (ref) async => ConductionListResponse(
            sessions: sessions,
            totalRecords: totalRecords,
            conductedRecords: conductedRecords,
          ),
        ),
      ],
      child: const MaterialApp(home: ConductionListScreen(classId: _classId)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  test('the kind reads as a label, and nothing when it was not recorded', () {
    expect(_session(1, 1, kind: 'Offline').sessionKindLabel, 'In person');
    expect(_session(1, 1, kind: 'Online').sessionKindLabel, 'Online');
    expect(_session(1, 1).sessionKindLabel, isNull);
  });

  testWidgets('each conducted session shows its kind, and one recorded before '
      'the kind existed shows nothing', (tester) async {
    await _pump(tester, [
      _session(1, 12, kind: 'Online'),
      _session(2, 5, kind: 'Offline'),
      _session(3, 1),
      _session(4, 2, held: false),
    ]);

    final labels = find.byKey(const ValueKey('session-kind-label'));
    expect(labels, findsNWidgets(2));
    expect(
      find.descendant(of: labels.first, matching: find.text('Online')),
      findsOneWidget,
    );
    expect(
      find.descendant(of: labels.last, matching: find.text('In person')),
      findsOneWidget,
    );
  });

  testWidgets('the counts cover every record of the class, not only the '
      'loaded ones (issue 402)', (tester) async {
    await _pump(
      tester,
      [_session(1, 12), _session(2, 5, held: false)],
      totalRecords: 265,
      conductedRecords: 240,
    );

    for (final (label, value) in [
      ('Total', '265'),
      ('Conducted', '240'),
      ('Missed', '25'),
    ]) {
      final chip = find.ancestor(
        of: find.text(value),
        matching: find.byType(Column),
      );
      expect(
        find.descendant(of: chip.first, matching: find.text(label)),
        findsOneWidget,
        reason: '$label $value',
      );
    }
  });

  test('the conducted count is read from the answer', () {
    final answer = ConductionListResponse.fromJson(const {
      'sessions': <dynamic>[],
      'totalRecords': 265,
      'conductedRecords': 240,
    });
    expect(answer.conductedRecords, 240);
    expect(answer.missedRecords, 25);
  });
}
