import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/classes/providers/filled_forms_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/conduction_form_screen.dart';
import 'package:the_strong_rope/features/classes/services/conduction_queue_store.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';

/// The offer to add a standard MCQ, made once a class form is saved (513).
const _classId = 42;
const _present = ConductionStudent(token: 900001, name: 'Ann', present: true);
const _question = 'Add an MCQ for this class?';

class _Filled extends FilledFormsNotifier {
  @override
  Set<String> build() => const {};

  @override
  Future<void> add(int classId, String day) async {}

  @override
  Future<void> remove(int classId, String day) async {}
}

class _Forms extends ClassesRepository {
  _Forms(this.log);

  final List<String> log;
  ApiException? failure;

  @override
  Future<ConductionSession> addConduction(
    int classId,
    Map<String, dynamic> payload,
  ) async {
    if (failure != null) throw failure!;
    log.add('saved');
    return ConductionSession(
      id: 1,
      conductedOn: DateTime(2026, 10, 20),
      conducted: true,
    );
  }

  @override
  Future<ConductionSession> updateConduction(
    int classId,
    int sessionId,
    Map<String, dynamic> payload,
  ) async {
    log.add('saved');
    return ConductionSession(
      id: sessionId,
      conductedOn: DateTime(2026, 10, 20),
      conducted: true,
    );
  }

  @override
  Future<ConductionDateCheck> checkConductionDate(
    int classId,
    DateTime date,
  ) async => const ConductionDateCheck();
}

class _Mcqs extends McqManageRepository {
  var asked = 0;
  Completer<void>? hold;
  Object? failure;
  var topics = [_quiz(copied: false)];

  static McqStandardTopic _quiz({required bool copied}) => McqStandardTopic(
    topic: 'Aqaed',
    subjects: [
      McqStandardSubject(
        subject: 'Book',
        quizzes: [
          McqStandardQuiz(
            id: 1,
            code: 'S1',
            topic: 'Aqaed',
            subject: 'Book',
            lesson: 'L',
            name: 'N',
            copied: copied,
          ),
        ],
      ),
    ],
  );

  @override
  Future<McqStandardResponse> getStandardQuizzes(int classId) async {
    asked++;
    await hold?.future;
    if (failure != null) throw failure!;
    return McqStandardResponse(topics: topics);
  }
}

class _MemoryStore extends ConductionQueueStore {
  final _saved = <int, List<QueuedConduction>>{};

  @override
  List<QueuedConduction> read(int token) => _saved[token] ?? const [];

  @override
  Future<void> write(int token, List<QueuedConduction> items) async =>
      _saved[token] = items;
}

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

Capabilities _holding(List<String> permissions) => Capabilities.of(
  payload: PermissionsPayload(
    version: 5,
    permissions: permissions,
    scopes: const PermissionScopes(taught: [_classId]),
    issuedAt: '',
    revision: '0123456789abcdef',
  ),
  classes: null,
);

void main() {
  late List<String> log;
  late _Forms forms;
  late _Mcqs mcqs;
  late ProviderContainer container;

  setUp(() {
    log = [];
    forms = _Forms(log);
    mcqs = _Mcqs();
  });

  Future<void> save(
    WidgetTester tester, {
    String path = '/form',
    bool held = true,
    bool manages = true,
  }) async {
    tester.view.physicalSize = const Size(700, 4000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    const classInfo = ConductionClass(
      id: _classId,
      code: 'MK5',
      name: 'M',
      students: [_present],
    );
    container = ProviderContainer(
      overrides: [
        recentActionsMemberProvider.overrideWithValue(100),
        filledFormsProvider.overrideWith(_Filled.new),
        capabilitiesProvider.overrideWithValue(
          _holding(manages ? ['mcqs:manage:taught'] : const []),
        ),
        conductionQueueStoreProvider.overrideWithValue(_MemoryStore()),
        classesRepositoryProvider.overrideWithValue(forms),
        mcqManageRepositoryProvider.overrideWithValue(mcqs),
        isOfflineProvider.overrideWith(_Online.new),
        syllabusTopicsProvider(_classId).overrideWith((ref) async => const {}),
        conductionFormDataProvider(_classId).overrideWith(
          (ref) async => ConductionFormData(
            classInfo: classInfo,
            nextSessionDate: DateTime(2026, 10, 20),
          ),
        ),
        conductionSessionProvider((
          classId: _classId,
          sessionId: 5,
        )).overrideWith(
          (ref) async => ConductionEditData(
            session: ConductionSession(
              id: 5,
              conductedOn: DateTime(2026, 10, 20),
              conducted: true,
              aqaedConducted: true,
              aqaedTopic: 'Tawheed',
              duration: 60,
            ),
            attendance: const [_present],
          ),
        ),
      ],
    );
    final router = GoRouter(
      routes: [
        GoRoute(
          path: '/',
          builder: (_, _) => const Scaffold(body: Text('Class page')),
        ),
        GoRoute(
          path: '/form',
          builder: (_, _) => const ConductionFormScreen(classId: _classId),
        ),
        GoRoute(
          path: '/edit',
          builder: (_, _) =>
              const ConductionFormScreen(classId: _classId, sessionId: 5),
        ),
        GoRoute(
          path: '/classes/$_classId/mcq/manage/standard',
          builder: (_, state) =>
              Scaffold(body: Text('list ${state.uri.queryParameters}')),
        ),
      ],
    );
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    router.push(path);
    await tester.pumpAndSettle();
    if (!held) {
      await tester.tap(find.text('Not Conducted'));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextFormField).last, 'Eid');
    } else if (path == '/form') {
      await tester.tap(find.text('Aqaed (Beliefs)'));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.widgetWithText(TextFormField, 'Topic covered (required)...'),
        'Tawheed',
      );
      await tester.tap(find.byIcon(Icons.add));
    }
    await tester.tap(
      find.text(path == '/form' ? 'Save Conduction' : 'Update Conduction'),
    );
    // Not settled: a save in flight, or a list awaited, shows a spinner.
    for (var i = 0; i < 10; i++) {
      await tester.pump(const Duration(milliseconds: 100));
    }
  }

  Future<void> close(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox());
    container.dispose();
  }

  void expectLeft() {
    expect(find.text(_question), findsNothing);
    expect(find.byType(ConductionFormScreen), findsNothing);
    expect(find.text('Class page'), findsOneWidget);
  }

  testWidgets('TC-MCQFORM-R1-01 a held form is saved, then the offer is made; '
      'accepting opens the list for what was taught', (tester) async {
    await save(tester);

    expect(log, ['saved']);
    expect(find.text('Conduction saved successfully'), findsOneWidget);
    expect(find.text(_question), findsOneWidget);

    await tester.tap(find.text('Choose an MCQ'));
    await tester.pumpAndSettle();
    expect(find.text('list {taught: aqaed}'), findsOneWidget);

    await tester.binding.handlePopRoute();
    await tester.pumpAndSettle();
    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R3-01 Skip leaves the form as today', (tester) async {
    await save(tester);
    await tester.tap(find.text('Skip'));
    await tester.pumpAndSettle();

    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R3-01 so does closing the offer', (tester) async {
    await save(tester);
    expect(find.text(_question), findsOneWidget);
    await tester.tapAt(const Offset(20, 20));
    await tester.pumpAndSettle();

    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R4-01 no offer without the right to manage MCQs', (
    tester,
  ) async {
    await save(tester, manages: false);

    expect(log, ['saved']);
    expect(mcqs.asked, 0);
    expectLeft();
    await close(tester);
  });

  for (final (what, topics) in [
    ('every one is in the class', [_Mcqs._quiz(copied: true)]),
    ('there is none', <McqStandardTopic>[]),
  ]) {
    testWidgets('TC-MCQFORM-R4-01 no offer when $what', (tester) async {
      mcqs.topics = topics;
      await save(tester);

      expect(mcqs.asked, 1);
      expectLeft();
      await close(tester);
    });
  }

  testWidgets('TC-MCQFORM-R5-01 no offer for a form kept on the device', (
    tester,
  ) async {
    forms.failure = const ApiException('offline', 0);
    await save(tester);

    expect(container.read(conductionQueueProvider), hasLength(1));
    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R5-01 a list that fails is not mentioned', (
    tester,
  ) async {
    mcqs.failure = const ApiException('List is down', 500);
    await save(tester);

    expect(mcqs.asked, 1);
    expect(find.textContaining('List is down'), findsNothing);
    expect(find.text('Conduction saved successfully'), findsOneWidget);
    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R5-01 a list slower than 3 seconds is not waited '
      'for', (tester) async {
    mcqs.hold = Completer<void>();
    await save(tester);
    expect(log, ['saved']);
    expect(find.byType(ConductionFormScreen), findsOneWidget);

    await tester.pump(const Duration(seconds: 3));
    await tester.pumpAndSettle();
    expectLeft();
    mcqs.hold!.complete();
    await tester.pumpAndSettle();
    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R6-01 no offer for an edit', (tester) async {
    await save(tester, path: '/edit');

    expect(log, ['saved']);
    expect(mcqs.asked, 0);
    expectLeft();
    await close(tester);
  });

  testWidgets('TC-MCQFORM-R6-01 no offer for a class not held', (tester) async {
    await save(tester, held: false);

    expect(log, ['saved']);
    expect(mcqs.asked, 0);
    expectLeft();
    await close(tester);
  });
}
