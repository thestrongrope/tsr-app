import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/admin/models/standard_mcqs.dart';
import 'package:the_strong_rope/features/admin/providers/standard_mcqs_provider.dart';
import 'package:the_strong_rope/features/admin/screens/mcq_reviews_screen.dart';
import 'package:the_strong_rope/features/admin/screens/standard_mcqs_screen.dart';

import 'mcq_fakes.dart';

/// Translating and reviewing on the MCQ page (issue 648, release 2).

const _gujarati = McqText(
  language: McqLanguage.gujarati,
  code: 'GU-T-1',
  topic: 'અકાએદ',
  subject: 'કિતાબ',
  lesson: '1',
  name: 'એક',
  questions: [McqQuestion(question: 'પ્રશ્ન', answer: 'જવાબ', option1: 'બીજો')],
  state: 'draft',
  version: 1,
  byAi: true,
  faults: ['Question 1: the Arabic of the question is not as in the English.'],
);

const _assigned = McqItem(
  id: 9,
  code: 'T-2',
  levels: [3],
  topic: 'Aqaed',
  subject: 'Book',
  lesson: '2',
  name: 'Two',
  questionCount: 1,
  states: {McqLanguage.english: 'in_use', McqLanguage.gujarati: 'look_again'},
  assignees: {McqLanguage.gujarati: McqPerson(900201, 'Test Reviewer')},
  byAi: {McqLanguage.gujarati},
);

const _review = McqReviewItem(
  setId: 7,
  language: McqLanguage.gujarati,
  code: 'GU-T-1',
  subject: 'Book',
  lesson: '1',
  name: 'One',
  state: 'look_again',
);

Future<void> _pump(
  WidgetTester tester,
  FakeMcqRepository repo,
  Widget screen, {
  bool wide = false,
}) async {
  tester.view.physicalSize = wide
      ? const Size(1600, 1000)
      : const Size(420, 1800);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        standardMcqsRepositoryProvider.overrideWithValue(repo),
        wideLayoutPlatformProvider.overrideWithValue(wide),
      ],
      child: MaterialApp(home: screen),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _tap(WidgetTester tester, String key) async {
  final finder = find.byKey(Key(key));
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Future<void> _choose(WidgetTester tester, String key, String choice) async {
  await _tap(tester, key);
  await tester.tap(find.text(choice).last);
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the list names who has a text, an AI draft and another look', (
    tester,
  ) async {
    final repo = FakeMcqRepository()..items = const [_assigned];

    await _pump(tester, repo, const StandardMcqsScreen());

    expect(
      find.text(
        'Gujarati: Needs another look, drafted by AI, with Test Reviewer',
      ),
      findsOneWidget,
    );
  });

  testWidgets('TC-MCQT-R17-01 the list is narrowed by language, state and '
      'reviewer', (tester) async {
    final repo = FakeMcqRepository();
    await _pump(tester, repo, const StandardMcqsScreen());

    await _tap(tester, 'mcq-review-filters');
    await _choose(tester, 'mcq-filter-language', 'Gujarati');
    await _choose(tester, 'mcq-filter-state', 'Not written');
    await _choose(tester, 'mcq-filter-reviewer', 'Test Reviewer');

    expect(repo.filters.last.language, McqLanguage.gujarati);
    expect(repo.filters.last.state, 'missing');
    expect(repo.filters.last.assignee, 900201);
  });

  testWidgets('chosen lessons are assigned to a reviewer in one language', (
    tester,
  ) async {
    final repo = FakeMcqRepository()..items = const [mcqItem, _assigned];
    await _pump(tester, repo, const StandardMcqsScreen());

    await _tap(tester, 'mcq-select');
    await _tap(tester, 'mcq-set-7');
    await _tap(tester, 'mcq-set-9');
    await _tap(tester, 'mcq-assign');
    await _choose(tester, 'mcq-assign-language', 'Gujarati');
    await _choose(tester, 'mcq-assign-reviewer', 'Test Reviewer');
    await _tap(tester, 'mcq-assign-confirm');

    expect(repo.calls, ['assign gu [7, 9] 900201']);
    expect(find.byKey(const Key('mcq-assign')), findsNothing);
  });

  testWidgets('an assignment is taken away by choosing nobody', (tester) async {
    final repo = FakeMcqRepository();
    await _pump(tester, repo, const StandardMcqsScreen());

    await _tap(tester, 'mcq-select');
    await _tap(tester, 'mcq-set-7');
    await _tap(tester, 'mcq-assign');
    await _choose(tester, 'mcq-assign-language', 'Roman Urdu');
    await _choose(tester, 'mcq-assign-reviewer', 'Nobody (take it away)');
    await _tap(tester, 'mcq-assign-confirm');

    expect(repo.calls, ['assign ur [7] null']);
  });

  testWidgets('the terms of a language are changed and added', (tester) async {
    final repo = FakeMcqRepository()
      ..stored = const [McqTerm('subject', 'Book', 'કિતાબ')];
    await _pump(tester, repo, const StandardMcqsScreen());

    await _tap(tester, 'mcq-terms');
    await _tap(tester, 'mcq-terms-gu');
    await _tap(tester, 'mcq-term-subject-Book');
    await tester.enterText(find.byKey(const Key('mcq-term-text')), 'પુસ્તક');
    await _tap(tester, 'mcq-term-save');
    await _tap(tester, 'mcq-term-add');
    await _choose(tester, 'mcq-term-kind', 'Word');
    await tester.enterText(find.byKey(const Key('mcq-term-english')), 'Imam');
    await tester.enterText(find.byKey(const Key('mcq-term-text')), 'ઇમામ');
    await _tap(tester, 'mcq-term-save');

    expect(repo.calls, [
      'term gu subject Book પુસ્તક',
      'term gu word Imam ઇમામ',
    ]);
  });

  testWidgets('TC-MCQT-R19-02 on a computer a reviewer opens an MCQ, corrects '
      'it under the English and puts it in use', (tester) async {
    final repo = FakeMcqRepository()
      ..gujarati = _gujarati
      ..reviews = const McqReviews(toCheck: 1, toDraft: 0, items: [_review]);
    await _pump(tester, repo, const McqReviewsScreen(), wide: true);

    await _tap(tester, 'mcq-review-7-gu');

    final english = tester.getTopLeft(find.text('English question'));
    final gujarati = tester.getTopLeft(find.text('પ્રશ્ન'));
    expect(gujarati.dx, greaterThan(english.dx));
    expect(find.text('Urdu sawal'), findsNothing);
    expect(find.byKey(const Key('mcq-edit-en')), findsNothing);
    expect(find.byKey(const Key('mcq-approve-en')), findsNothing);
    expect(find.text('Drafted by AI'), findsOneWidget);
    expect(find.text(_gujarati.faults.single), findsOneWidget);

    await _tap(tester, 'mcq-edit-gu');
    await tester.enterText(find.byKey(const Key('mcq-q0-answer')), 'સાચો');
    await _tap(tester, 'mcq-save');
    await _tap(tester, 'mcq-approve-gu');

    expect(repo.calls, ['save 7 gu 1', 'approve 7 gu 1']);
  });

  testWidgets('on a phone the translation stands under the English', (
    tester,
  ) async {
    final repo = FakeMcqRepository()
      ..gujarati = _gujarati
      ..reviews = const McqReviews(toCheck: 1, toDraft: 0, items: [_review]);
    await _pump(tester, repo, const McqReviewsScreen());

    await _tap(tester, 'mcq-review-7-gu');

    expect(
      tester.getTopLeft(find.text('પ્રશ્ન')).dy,
      greaterThan(tester.getTopLeft(find.text('English question')).dy),
    );
    expect(find.byKey(const Key('mcq-language-ur')), findsNothing);
  });

  testWidgets('a reviewer is not offered to take a text out of use', (
    tester,
  ) async {
    final repo = FakeMcqRepository()
      ..gujarati = const McqText(
        language: McqLanguage.gujarati,
        code: 'GU-T-1',
        state: 'look_again',
        version: 1,
        inUse: true,
      )
      ..reviews = const McqReviews(toCheck: 1, toDraft: 0, items: [_review]);
    await _pump(tester, repo, const McqReviewsScreen(), wide: true);

    await _tap(tester, 'mcq-review-7-gu');

    expect(find.byKey(const Key('mcq-approve-gu')), findsOneWidget);
    expect(find.byKey(const Key('mcq-withdraw-gu')), findsNothing);
  });

  testWidgets('the list of MCQs to check says when there is none', (
    tester,
  ) async {
    await _pump(tester, FakeMcqRepository(), const McqReviewsScreen());

    expect(find.text('No MCQ is waiting for you.'), findsOneWidget);
  });

  testWidgets('a refusal of the list is shown in the server\'s words', (
    tester,
  ) async {
    final repo = FakeMcqRepository()
      ..refusal = const ApiException('Not now.', 409);
    await _pump(tester, repo, const McqReviewsScreen());

    expect(find.textContaining('Not now.'), findsOneWidget);
  });

  testWidgets('the history says an AI app drafted it and a name changed', (
    tester,
  ) async {
    final repo = FakeMcqRepository()
      ..levelEntries = [
        McqHistoryEntry(
          at: DateTime.utc(2027, 1, 2, 11),
          by: 'Page Editor',
          action: 'drafted:claude-code',
        ),
        McqHistoryEntry(
          at: DateTime.utc(2027, 1, 2, 12),
          by: 'Page Editor',
          action: 'renamed',
          before: const McqContent(),
        ),
      ];
    await _pump(tester, repo, const StandardMcqsScreen(), wide: true);
    await _tap(tester, 'mcq-set-7');

    await _tap(tester, 'mcq-history-en');

    expect(find.text('Drafted by AI (claude-code) for Page Editor'), findsOne);
    expect(find.text('Name changed under Terms by Page Editor'), findsOne);
  });
}
