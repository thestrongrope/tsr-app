import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/admin/models/standard_mcqs.dart';
import 'package:the_strong_rope/features/admin/providers/standard_mcqs_provider.dart';
import 'package:the_strong_rope/features/admin/repositories/standard_mcqs_repository.dart';
import 'package:the_strong_rope/features/admin/screens/standard_mcqs_screen.dart';

McqText _text(McqLanguage language, String question, String answer) => McqText(
  language: language,
  code: '${language.id.toUpperCase()}-T-1',
  topic: 'Aqaed',
  subject: 'Book',
  lesson: '1',
  name: 'One',
  questions: [
    McqQuestion(question: question, answer: answer, option1: 'other'),
  ],
  state: 'draft',
  version: 1,
);

const _item = McqItem(
  id: 7,
  code: 'T-1',
  levels: [2],
  topic: 'Aqaed',
  subject: 'Book',
  lesson: '1',
  name: 'One',
  questionCount: 1,
  states: {McqLanguage.english: 'in_use', McqLanguage.urdu: 'draft'},
);

class _FakeRepository implements StandardMcqsRepository {
  final calls = <String>[];
  final filters = <McqFilter>[];
  Object? refusal;
  Object? pasteRefusal;
  McqText? urdu;
  Map<String, int>? sentVersions;
  List<McqHistoryEntry> levelEntries = const [];
  McqContent? saved;
  McqPaste paste = const McqPaste(saved: false, lessons: [], faults: []);

  @override
  Future<McqPage> list(McqFilter filter) async {
    filters.add(filter);
    return const McqPage(
      levels: [McqLevel(2, 'Abuzar'), McqLevel(3, 'Miqdad')],
      books: [McqBook(topic: 'Aqaed', subject: 'Book')],
      sets: [_item],
    );
  }

  @override
  Future<McqSet> get(int id) async => McqSet(
    id: id,
    code: 'T-1',
    levels: const [2],
    texts: [
      _text(McqLanguage.english, 'English question', 'English right'),
      urdu ?? _text(McqLanguage.urdu, 'Urdu sawal', 'Urdu jawab'),
    ],
  );

  @override
  Future<int> create(String code, List<int> levels, McqContent content) async {
    calls.add('create $code $levels');
    saved = content;
    return 8;
  }

  @override
  Future<void> save(
    int id,
    McqLanguage language,
    int version,
    McqContent content,
  ) async {
    calls.add('save $id ${language.id} $version');
    saved = content;
  }

  @override
  Future<void> approve(int id, McqLanguage language, int version) async {
    calls.add('approve $id ${language.id} $version');
    if (refusal case final e?) throw e;
  }

  @override
  Future<void> withdraw(int id, McqLanguage language, int version) async {
    calls.add('withdraw $id ${language.id} $version');
    if (refusal case final e?) throw e;
  }

  @override
  Future<List<McqHistoryEntry>> history(int id, McqLanguage language) async => [
    ...levelEntries,
    McqHistoryEntry(
      at: DateTime.utc(2027, 1, 2, 10),
      by: 'Page Editor',
      action: 'saved',
      before: _text(McqLanguage.english, 'Old question', 'Old right').content,
    ),
  ];

  @override
  Future<McqPaste> pasteRows(
    McqLanguage language,
    int level,
    String text, {
    required bool preview,
    Map<String, int> versions = const {},
  }) async {
    calls.add('paste ${language.id} $level $preview');
    if (!preview) {
      sentVersions = versions;
      if (pasteRefusal case final e?) throw e;
    }
    return McqPaste(
      saved: !preview,
      lessons: paste.lessons,
      faults: paste.faults,
    );
  }
}

Future<_FakeRepository> _open(WidgetTester tester, {bool wide = false}) async {
  tester.view.physicalSize = wide
      ? const Size(1600, 1000)
      : const Size(420, 1800);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final repo = _FakeRepository();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        standardMcqsRepositoryProvider.overrideWithValue(repo),
        wideLayoutPlatformProvider.overrideWithValue(wide),
      ],
      child: const MaterialApp(home: StandardMcqsScreen()),
    ),
  );
  await tester.pumpAndSettle();
  return repo;
}

Future<void> _tap(WidgetTester tester, String key) async {
  final finder = find.byKey(Key(key));
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Future<void> _type(WidgetTester tester, String key, String text) async {
  final finder = find.byKey(Key(key));
  await tester.ensureVisible(finder);
  await tester.enterText(finder, text);
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the list shows the lessons and the state of each language', (
    tester,
  ) async {
    await _open(tester);

    expect(find.text('Standard MCQs'), findsOneWidget);
    expect(find.textContaining('T-1'), findsWidgets);
    expect(find.text('English: In use'), findsOneWidget);
    expect(find.text('Roman Urdu: Draft'), findsOneWidget);
    expect(find.text('Gujarati: Not written'), findsOneWidget);
  });

  testWidgets('a search asks the server again', (tester) async {
    final repo = await _open(tester);

    await _type(tester, 'mcq-search', 'needle');
    await tester.pump(const Duration(milliseconds: 500));
    await tester.pumpAndSettle();

    expect(repo.filters.last.search, 'needle');
  });

  testWidgets('TC-MCQT-R10-02 a wide window shows the languages side by side', (
    tester,
  ) async {
    await _open(tester, wide: true);

    await _tap(tester, 'mcq-set-7');

    final english = tester.getTopLeft(find.text('English question'));
    final urdu = tester.getTopLeft(find.text('Urdu sawal'));
    expect(urdu.dx, greaterThan(english.dx));
    expect(urdu.dy, english.dy);
    expect(find.text('Right answer'), findsNWidgets(2));
    expect(find.byKey(const Key('mcq-edit-gu')), findsOneWidget);
    expect(find.byKey(const Key('mcq-set-7')), findsOneWidget);
  });

  testWidgets(
    'a narrow window shows one language at a time under the English',
    (tester) async {
      await _open(tester);

      await _tap(tester, 'mcq-set-7');

      final english = tester.getTopLeft(find.text('English question'));
      expect(
        tester.getTopLeft(find.text('Urdu sawal')).dy,
        greaterThan(english.dy),
      );

      await _tap(tester, 'mcq-language-gu');

      expect(find.text('English question'), findsOneWidget);
      expect(find.text('Urdu sawal'), findsNothing);
    },
  );

  testWidgets('a text is put in use with the version that was read', (
    tester,
  ) async {
    final repo = await _open(tester, wide: true);
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-approve-ur');

    expect(repo.calls, ['approve 7 ur 1']);
  });

  testWidgets('a refusal is shown in the server\'s words', (tester) async {
    final repo = await _open(tester, wide: true);
    repo.refusal = const ApiException(
      'Someone else saved this MCQ since you opened it. Open it again.',
      409,
    );
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-approve-en');

    expect(find.textContaining('Someone else saved'), findsOneWidget);
  });

  testWidgets('a translation is written under its English questions', (
    tester,
  ) async {
    final repo = await _open(tester, wide: true);
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-edit-gu');

    expect(find.text('English question'), findsWidgets);
    await _type(tester, 'mcq-topic', 'વિષય');
    await _type(tester, 'mcq-q0-question', 'પ્રશ્ન');
    await _type(tester, 'mcq-q0-answer', 'જવાબ');
    await _tap(tester, 'mcq-save');

    expect(repo.calls, ['save 7 gu 0']);
    expect(repo.saved!.topic, 'વિષય');
    expect(repo.saved!.questions.single.answer, 'જવાબ');
  });

  testWidgets('leaving a changed text asks first', (tester) async {
    final repo = await _open(tester, wide: true);
    await _tap(tester, 'mcq-set-7');
    await _tap(tester, 'mcq-edit-en');
    await _type(tester, 'mcq-name', 'Two');

    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();

    expect(find.text('Leave without saving?'), findsOneWidget);
    await tester.tap(find.text('Keep editing'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('mcq-save')), findsOneWidget);
    expect(repo.calls, isEmpty);
  });

  testWidgets('a new lesson is written with its code and levels', (
    tester,
  ) async {
    final repo = await _open(tester, wide: true);

    await _tap(tester, 'mcq-new');
    await _type(tester, 'mcq-code', 'T-9');
    await _tap(tester, 'mcq-level-3');
    await _type(tester, 'mcq-topic', 'Aqaed');
    await _tap(tester, 'mcq-add-question');
    await _type(tester, 'mcq-q0-question', 'Q');
    await _type(tester, 'mcq-q0-answer', 'A');
    await _tap(tester, 'mcq-save');

    expect(repo.calls, ['create T-9 [3]']);
    expect(repo.saved!.questions.single.question, 'Q');
  });

  testWidgets('pasted rows are shown first, and a fault stops the save', (
    tester,
  ) async {
    final repo = await _open(tester);
    await _tap(tester, 'mcq-paste');
    repo.paste = const McqPaste(
      saved: false,
      lessons: [
        McqPasted(code: 'EN-T-2', name: 'Two', questions: 3, change: 'new'),
      ],
      faults: [McqFault(4, 'The question is empty')],
    );

    await _tap(tester, 'mcq-paste-level');
    await tester.tap(find.text('Miqdad').last);
    await tester.pumpAndSettle();
    await _type(tester, 'mcq-paste-text', 'rows');
    await _tap(tester, 'mcq-paste-preview');

    expect(find.text('Row 4: The question is empty'), findsOneWidget);
    expect(find.textContaining('EN-T-2'), findsOneWidget);
    expect(
      tester
          .widget<FilledButton>(find.byKey(const Key('mcq-paste-save')))
          .enabled,
      isFalse,
    );

    repo.paste = const McqPaste(
      saved: false,
      lessons: [
        McqPasted(code: 'EN-T-2', name: 'Two', questions: 3, change: 'new'),
      ],
      faults: [],
    );
    await _tap(tester, 'mcq-paste-preview');
    await _tap(tester, 'mcq-paste-save');

    expect(repo.calls, [
      'paste en 3 true',
      'paste en 3 true',
      'paste en 3 false',
    ]);
  });

  testWidgets('the history says who and shows the text before', (tester) async {
    await _open(tester, wide: true);
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-history-en');

    expect(find.textContaining('Page Editor'), findsOneWidget);
    await tester.tap(find.textContaining('Page Editor'));
    await tester.pumpAndSettle();
    expect(find.text('Old question'), findsOneWidget);
  });

  Future<void> previewRows(WidgetTester tester, _FakeRepository repo) async {
    await _tap(tester, 'mcq-paste');
    await _tap(tester, 'mcq-paste-level');
    await tester.tap(find.text('Abuzar').last);
    await tester.pumpAndSettle();
    await _type(tester, 'mcq-paste-text', 'rows');
    await _tap(tester, 'mcq-paste-preview');
  }

  const shorter = McqPaste(
    saved: false,
    lessons: [
      McqPasted(
        code: 'EN-T-1',
        name: 'One',
        questions: 1,
        change: 'changed',
        version: 4,
        questionsNow: 3,
        addsLevel: 'Abuzar',
      ),
      McqPasted(code: 'EN-T-2', name: 'Two', questions: 2, change: 'new'),
    ],
    faults: [],
  );

  testWidgets(
    'the preview says a new level and a changed number of questions, and the '
    'save sends the versions back',
    (tester) async {
      final repo = await _open(tester);
      repo.paste = shorter;
      await previewRows(tester, repo);

      expect(find.textContaining('Will also be offered to Abuzar'), findsOne);
      expect(find.textContaining('3 questions now, 1 after'), findsOne);
      expect(find.textContaining('2 questions'), findsOne);

      await _tap(tester, 'mcq-paste-save');

      expect(repo.sentVersions, {'EN-T-1': 4, 'EN-T-2': 0});
    },
  );

  testWidgets('a refused save says why and asks for a new preview', (
    tester,
  ) async {
    final repo = await _open(tester);
    repo.paste = shorter;
    repo.pasteRefusal = const ApiException(
      'Someone else saved this MCQ since you opened it. Open it again.',
      409,
    );
    await previewRows(tester, repo);

    await _tap(tester, 'mcq-paste-save');

    expect(find.textContaining('Someone else saved this MCQ'), findsOne);
    expect(
      tester
          .widget<FilledButton>(find.byKey(const Key('mcq-paste-save')))
          .enabled,
      isFalse,
    );
  });

  testWidgets('the history says which level a paste added', (tester) async {
    final repo = await _open(tester, wide: true);
    repo.levelEntries = [
      McqHistoryEntry(
        at: DateTime.utc(2027, 1, 2, 11),
        by: 'Page Editor',
        action: 'level:Abuzar',
      ),
    ];
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-history-en');

    expect(find.text('Level Abuzar added by Page Editor'), findsOne);
    expect(find.textContaining('first text'), findsNothing);
  });

  McqText urduText({required String state, required bool inUse}) => McqText(
    language: McqLanguage.urdu,
    code: 'UR-T-1',
    state: state,
    version: 5,
    inUse: inUse,
  );

  testWidgets('taking out of use is offered only where something is in use', (
    tester,
  ) async {
    final repo = await _open(tester, wide: true);
    repo.urdu = urduText(state: 'draft', inUse: false);
    await _tap(tester, 'mcq-set-7');

    expect(find.byKey(const Key('mcq-withdraw-ur')), findsNothing);
    expect(find.text('An older wording is still in use.'), findsNothing);
  });

  testWidgets(
    'a draft with an older wording in use says so and is taken out of use only '
    'after a question',
    (tester) async {
      final repo = await _open(tester, wide: true);
      repo.urdu = urduText(state: 'draft', inUse: true);
      await _tap(tester, 'mcq-set-7');
      expect(find.text('An older wording is still in use.'), findsOne);

      await _tap(tester, 'mcq-withdraw-ur');
      expect(
        find.text(
          'Take this MCQ out of use? Classes will no longer be offered it. '
          'Classes that already have it keep it.',
        ),
        findsOne,
      );
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(repo.calls, isEmpty);

      await _tap(tester, 'mcq-withdraw-ur');
      await _tap(tester, 'mcq-withdraw-confirm');

      expect(repo.calls, ['withdraw 7 ur 5']);
    },
  );

  testWidgets('the history says a text was taken out of use', (tester) async {
    final repo = await _open(tester, wide: true);
    repo.levelEntries = [
      McqHistoryEntry(
        at: DateTime.utc(2027, 1, 2, 11),
        by: 'Page Editor',
        action: 'withdrawn',
        before: const McqContent(),
      ),
    ];
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-history-en');

    expect(find.text('Taken out of use by Page Editor'), findsOne);
  });
}
