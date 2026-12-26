import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/conduction_list_screen.dart';
import 'package:the_strong_rope/features/classes/services/conduction_queue_store.dart';
import 'package:the_strong_rope/features/classes/widgets/conduction_detail_sheet.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';

/// Issue 402: Class Conduction shows a period, its figures open their records,
/// and every record can be reached.
const _classId = 42;
const _readOnlyNote = 'This record can no longer be edited.';

typedef _Ask = ({String? from, String? to, bool? conducted, int page});

class _MemoryStore extends ConductionQueueStore {
  @override
  List<QueuedConduction> read(int token) => const [];

  @override
  Future<void> write(int token, List<QueuedConduction> items) async {}
}

ConductionSession _session(int day, {bool held = true}) => ConductionSession(
  id: day,
  conductedOn: DateTime(2026, 10, day),
  conducted: held,
  duration: 30,
  nonConductionReason: held ? null : 'Rain $day',
);

/// Answers as the server does: two sessions to a page, the figures never
/// narrowed by the filter. The missed one is on the second page.
class _FakeRepository extends ClassesRepository {
  final asked = <_Ask>[];
  List<ConductionSession> sessions = [
    _session(20),
    _session(19),
    _session(2, held: false),
  ];

  @override
  Future<ConductionListResponse> getConductionSessions(
    int classId, {
    int page = 1,
    int pageSize = 20,
    String? from,
    String? to,
    bool? conducted,
  }) async {
    asked.add((from: from, to: to, conducted: conducted, page: page));
    final listed = [
      for (final s in sessions)
        if (conducted == null || s.conducted == conducted) s,
    ];
    return ConductionListResponse(
      sessions: listed.skip((page - 1) * 2).take(2).toList(),
      totalRecords: sessions.length,
      conductedRecords: sessions.where((s) => s.conducted).length,
      totalPages: (listed.length / 2).ceil(),
      page: page,
    );
  }
}

Future<_FakeRepository> _pump(
  WidgetTester tester, {
  _FakeRepository? repository,
}) async {
  tester.view.physicalSize = const Size(800, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final fake = repository ?? _FakeRepository();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        recentActionsMemberProvider.overrideWithValue(100),
        conductionQueueStoreProvider.overrideWithValue(_MemoryStore()),
        classesRepositoryProvider.overrideWithValue(fake),
      ],
      child: const MaterialApp(home: ConductionListScreen(classId: _classId)),
    ),
  );
  await tester.pumpAndSettle();
  return fake;
}

Finder _chip(String name) => find.byKey(ValueKey('conduction-chip-$name'));

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

/// The chip's accessible label and whether it is marked.
void _expectChip(
  WidgetTester tester,
  String name,
  String label, {
  required bool chosen,
}) => expect(
  tester.getSemantics(_chip(name)),
  isSemantics(
    label: label,
    isButton: true,
    hasSelectedState: true,
    isSelected: chosen,
    hasTapAction: true,
  ),
);

Future<void> _pickDates(WidgetTester tester, String from, String to) async {
  await _tap(tester, find.byKey(const ValueKey('conduction-period')));
  await _tap(tester, find.byIcon(Icons.edit_outlined));
  final fields = find.descendant(
    of: find.byType(DateRangePickerDialog),
    matching: find.byType(TextField),
  );
  await tester.enterText(fields.at(0), from);
  await tester.enterText(fields.at(1), to);
  await _tap(tester, find.text('OK'));
}

void main() {
  test('only what is chosen is sent', () {
    expect(ClassesRepository.conductionQuery(), {'page': 1, 'pageSize': 20});
    expect(
      ClassesRepository.conductionQuery(
        page: 2,
        from: '2026-10-01',
        to: '2026-10-31',
        conducted: false,
      ),
      {
        'page': 2,
        'pageSize': 20,
        'from': '2026-10-01',
        'to': '2026-10-31',
        'conducted': 0,
      },
    );
    expect(ClassesRepository.conductionQuery(conducted: true)['conducted'], 1);
  });

  testWidgets('it opens on all time and all records', (tester) async {
    final fake = await _pump(tester);

    expect(find.text('All time'), findsOneWidget);
    expect(find.byKey(const ValueKey('conduction-period-clear')), findsNothing);
    expect(fake.asked, [(from: null, to: null, conducted: null, page: 1)]);
    _expectChip(
      tester,
      'total',
      'Total: 3. Showing all sessions',
      chosen: true,
    );
    _expectChip(
      tester,
      'missed',
      'Missed: 1. Tap to show missed sessions only',
      chosen: false,
    );
  });

  testWidgets('a figure shows its records and is marked; again, or Total, '
      'shows all', (tester) async {
    final fake = await _pump(tester);

    await _tap(tester, _chip('missed'));
    expect(fake.asked.last.conducted, false);
    expect(find.text('Rain 2'), findsOneWidget);
    expect(find.text('Tue, Oct 20, 2026'), findsNothing);
    _expectChip(
      tester,
      'missed',
      'Missed: 1. Showing missed sessions only. Tap to show all sessions',
      chosen: true,
    );
    _expectChip(
      tester,
      'total',
      'Total: 3. Tap to show all sessions',
      chosen: false,
    );

    await _tap(tester, _chip('missed'));
    expect(find.text('Tue, Oct 20, 2026'), findsOneWidget);
    _expectChip(
      tester,
      'total',
      'Total: 3. Showing all sessions',
      chosen: true,
    );

    await _tap(tester, _chip('conducted'));
    expect(fake.asked.last.conducted, true);
    expect(find.text('Rain 2'), findsNothing);

    await _tap(tester, _chip('total'));
    _expectChip(
      tester,
      'conducted',
      'Conducted: 2. Tap to show conducted sessions only',
      chosen: false,
    );
  });

  testWidgets('load more reaches the older records, and a new filter starts '
      'from page 1', (tester) async {
    final fake = await _pump(tester);
    expect(find.text('Rain 2'), findsNothing);

    await _tap(tester, find.text('Load more'));
    expect(find.text('Rain 2'), findsOneWidget);
    expect(find.text('Tue, Oct 20, 2026'), findsOneWidget);
    expect(find.text('Load more'), findsNothing);
    expect(fake.asked.last.page, 2);

    fake.asked.clear();
    await _tap(tester, _chip('conducted'));
    expect(fake.asked, [(from: null, to: null, conducted: true, page: 1)]);
  });

  testWidgets('a chosen period is shown and asked for, and all time comes '
      'back', (tester) async {
    final fake = await _pump(tester);
    await _tap(tester, find.text('Load more'));
    fake.asked.clear();

    await _pickDates(tester, '10/01/2025', '10/31/2025');

    expect(fake.asked, [
      (from: '2025-10-01', to: '2025-10-31', conducted: null, page: 1),
    ]);
    expect(find.text('Oct 1, 2025 to Oct 31, 2025'), findsOneWidget);

    await _tap(tester, find.byKey(const ValueKey('conduction-period-clear')));
    expect(fake.asked.last, (from: null, to: null, conducted: null, page: 1));
    expect(find.text('All time'), findsOneWidget);
  });

  testWidgets('a refresh after an edit keeps the period and the filter', (
    tester,
  ) async {
    final fake = await _pump(tester);
    await _pickDates(tester, '10/01/2025', '10/31/2025');
    await _tap(tester, _chip('missed'));
    fake.asked.clear();

    // What the form and the offline queue do once a record is saved.
    ProviderScope.containerOf(
      tester.element(find.byType(ConductionListScreen)),
    ).invalidate(conductionSessionsProvider);
    await tester.pumpAndSettle();

    expect(fake.asked, [
      (from: '2025-10-01', to: '2025-10-31', conducted: false, page: 1),
    ]);
  });

  testWidgets('an empty filtered list does not claim there are no records', (
    tester,
  ) async {
    final fake = _FakeRepository()..sessions = [_session(20)];
    await _pump(tester, repository: fake);

    await _tap(tester, _chip('missed'));

    expect(find.text('No missed sessions'), findsOneWidget);
    expect(find.text('No conduction records yet'), findsNothing);
  });

  testWidgets('an old missed record says it can no longer be edited', (
    tester,
  ) async {
    await _pump(tester);
    await _tap(tester, _chip('missed'));

    await _tap(tester, find.text('Rain 2'));

    expect(find.text('Class Not Conducted'), findsOneWidget);
    expect(find.text(_readOnlyNote), findsOneWidget);
  });

  testWidgets('a sheet opened elsewhere claims nothing about editing', (
    tester,
  ) async {
    await tester.pumpWidget(
      ProviderScope(
        child: MaterialApp(
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () => showConductionDetailSheet(
                context,
                classId: _classId,
                session: _session(2, held: false),
              ),
              child: const Text('Open'),
            ),
          ),
        ),
      ),
    );

    await _tap(tester, find.text('Open'));

    expect(find.text(_readOnlyNote), findsNothing);
  });
}
