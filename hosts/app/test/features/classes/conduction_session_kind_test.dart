import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/conduction_form_screen.dart';
import 'package:the_strong_rope/features/classes/services/conduction_queue_store.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';

/// Issue 385: the form asks whether a conducted session was in person or online.
const _classId = 42;
const _sessionId = 7;
const _key = ValueKey('session-kind');

ConductionClass _class(String? format) => ConductionClass(
  id: _classId,
  code: 'C1',
  name: 'Class',
  level: 2,
  format: format,
  students: const [
    ConductionStudent(token: 1, name: 'Student One', present: true),
  ],
);

class _Repository extends ClassesRepository {
  final payloads = <Map<String, dynamic>>[];

  @override
  Future<ConductionSession> addConduction(
    int classId,
    Map<String, dynamic> payload,
  ) async {
    payloads.add(payload);
    return ConductionSession(
      id: 1,
      conductedOn: DateTime.parse(payload['conductedOn'] as String),
      conducted: true,
    );
  }

  @override
  Future<ConductionSession> updateConduction(
    int classId,
    int sessionId,
    Map<String, dynamic> payload,
  ) async {
    payloads.add(payload);
    return ConductionSession(
      id: sessionId,
      conductedOn: DateTime.parse(payload['conductedOn'] as String),
      conducted: true,
    );
  }

  @override
  Future<ConductionDateCheck> checkConductionDate(
    int classId,
    DateTime date,
  ) async => const ConductionDateCheck();
}

class _MemoryStore extends ConductionQueueStore {
  @override
  List<QueuedConduction> read(int token) => const [];

  @override
  Future<void> write(int token, List<QueuedConduction> items) async {}
}

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

List<Override> _common(_Repository repo) => [
  recentActionsMemberProvider.overrideWithValue(100),
  conductionQueueStoreProvider.overrideWithValue(_MemoryStore()),
  classesRepositoryProvider.overrideWithValue(repo),
  isOfflineProvider.overrideWith(_Online.new),
  syllabusTopicsProvider(_classId).overrideWith((ref) async => const {}),
];

Widget _app(Widget form) {
  final router = GoRouter(
    initialLocation: '/form',
    routes: [
      GoRoute(
        path: '/',
        builder: (_, _) => const Scaffold(body: Text('Class page')),
        routes: [GoRoute(path: 'form', builder: (_, _) => form)],
      ),
    ],
  );
  return MaterialApp.router(routerConfig: router);
}

Widget _wrapNew(_Repository repo, String? format) => ProviderScope(
  overrides: [
    ..._common(repo),
    conductionFormDataProvider(_classId).overrideWith(
      (ref) async => ConductionFormData(
        classInfo: _class(format),
        nextSessionDate: DateTime(2026, 10, 20),
        latestTopics: const {'akhlaq': 'Patience'},
      ),
    ),
  ],
  child: _app(const ConductionFormScreen(classId: _classId)),
);

Widget _wrapEdit(
  _Repository repo, {
  required String? format,
  required String? stored,
  bool conducted = true,
}) => ProviderScope(
  overrides: [
    ..._common(repo),
    conductionFormDataProvider(_classId).overrideWith(
      (ref) async => ConductionFormData(classInfo: _class(format)),
    ),
    conductionSessionProvider((
      classId: _classId,
      sessionId: _sessionId,
    )).overrideWith(
      (ref) async => ConductionEditData(
        classInfo: _class(format),
        session: ConductionSession(
          id: _sessionId,
          conductedOn: DateTime(2026, 10, 12),
          conducted: conducted,
          sessionKind: stored,
          akhlaqConducted: conducted,
          akhlaqTopic: conducted ? 'Patience' : null,
          nonConductionReason: conducted ? null : 'Eid holiday',
        ),
        attendance: const [
          ConductionStudent(token: 1, name: 'Student One', present: true),
        ],
      ),
    ),
  ],
  child: _app(
    const ConductionFormScreen(classId: _classId, sessionId: _sessionId),
  ),
);

/// The kind the control shows as chosen, or null when it is not on the form.
String? _chosen(WidgetTester tester) {
  final control = find.byKey(_key);
  if (control.evaluate().isEmpty) return null;
  return tester.widget<SegmentedButton<String>>(control).selected.single;
}

Future<void> _save(
  WidgetTester tester, {
  String label = 'Save Conduction',
}) async {
  final longer = find.byIcon(Icons.add);
  if (longer.evaluate().isNotEmpty) {
    await tester.ensureVisible(longer);
    await tester.tap(longer);
  }
  final save = find.text(label);
  await tester.scrollUntilVisible(
    save,
    120,
    scrollable: find.byType(Scrollable).first,
  );
  await tester.tap(save);
  await tester.pumpAndSettle();
}

Future<void> _tickAkhlaq(WidgetTester tester) async {
  final akhlaq = find.text('Akhlaq (Ethics)');
  await tester.ensureVisible(akhlaq);
  await tester.tap(akhlaq);
  await tester.pumpAndSettle();
}

void main() {
  test('the models read the class format and the session kind', () {
    final cls = ConductionClass.fromJson({'id': 1, 'format': 'Online'});
    final recorded = ConductionSession.fromJson({
      'id': 1,
      'conductedOn': '2026-10-12',
      'conducted': true,
      'sessionKind': 'Offline',
    });
    final old = ConductionSession.fromJson({
      'id': 2,
      'conductedOn': '2026-10-12',
      'conducted': true,
      'sessionKind': null,
    });

    expect(cls.format, 'Online');
    expect(recorded.sessionKind, 'Offline');
    expect(old.sessionKind, isNull);
  });

  testWidgets('a new form is preset to the class format and offers both '
      'choices', (tester) async {
    await tester.pumpWidget(_wrapNew(_Repository(), 'Online'));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(_key));

    expect(_chosen(tester), 'Online');
    expect(find.text('In person'), findsOneWidget);
    expect(find.text('Online'), findsOneWidget);
  });

  testWidgets('the class format is read without regard to case', (
    tester,
  ) async {
    await tester.pumpWidget(_wrapNew(_Repository(), 'ONLINE'));
    await tester.pumpAndSettle();

    expect(_chosen(tester), 'Online');
  });

  testWidgets('an in-person class presets In person', (tester) async {
    await tester.pumpWidget(_wrapNew(_Repository(), 'Offline'));
    await tester.pumpAndSettle();

    expect(_chosen(tester), 'Offline');
  });

  testWidgets('saving unchanged sends the preset kind', (tester) async {
    final repo = _Repository();
    await tester.pumpWidget(_wrapNew(repo, 'Online'));
    await tester.pumpAndSettle();
    await _tickAkhlaq(tester);
    await _save(tester);

    expect(repo.payloads.single['sessionKind'], 'Online');
  });

  testWidgets('a changed choice is the kind that is saved', (tester) async {
    final repo = _Repository();
    await tester.pumpWidget(_wrapNew(repo, 'Online'));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(_key));
    await tester.tap(find.text('In person'));
    await tester.pumpAndSettle();
    expect(_chosen(tester), 'Offline');
    await _tickAkhlaq(tester);
    await _save(tester);

    expect(repo.payloads.single['sessionKind'], 'Offline');
  });

  testWidgets('not conducted hides the choice and sends no kind', (
    tester,
  ) async {
    final repo = _Repository();
    await tester.pumpWidget(_wrapNew(repo, 'Online'));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.text('Not Conducted'));
    await tester.tap(find.text('Not Conducted'));
    await tester.pumpAndSettle();

    expect(find.byKey(_key), findsNothing);
    await tester.enterText(find.byType(TextFormField).last, 'Rain');
    await _save(tester);
    expect(repo.payloads.single['conducted'], false);
    expect(repo.payloads.single['sessionKind'], isNull);
  });

  testWidgets('an edit shows the stored kind, not the class format', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrapEdit(_Repository(), format: 'Online', stored: 'Offline'),
    );
    await tester.pumpAndSettle();

    expect(_chosen(tester), 'Offline');
  });

  testWidgets('an edit can change the kind', (tester) async {
    final repo = _Repository();
    await tester.pumpWidget(
      _wrapEdit(repo, format: 'Offline', stored: 'Offline'),
    );
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(_key));
    await tester.tap(find.text('Online'));
    await tester.pumpAndSettle();
    await _save(tester, label: 'Update Conduction');

    expect(repo.payloads.single['sessionKind'], 'Online');
  });

  testWidgets('an edit of a session recorded before the kind existed starts '
      'on the class format', (tester) async {
    await tester.pumpWidget(
      _wrapEdit(_Repository(), format: 'Online', stored: null),
    );
    await tester.pumpAndSettle();

    expect(_chosen(tester), 'Online');
  });

  testWidgets('an edit of a not-conducted session shows no choice', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrapEdit(
        _Repository(),
        format: 'Online',
        stored: null,
        conducted: false,
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(_key), findsNothing);
  });
}
