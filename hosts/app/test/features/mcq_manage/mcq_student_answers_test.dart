import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_scores_screen.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_student_answers_screen.dart';

final _scores = McqScoresResponse(
  quizId: 3,
  quizName: 'Wudu',
  items: [
    McqScoreEntry(
      token: 900001,
      name: 'Twin',
      submitted: DateTime(2026, 10, 1, 10),
      correct: 1,
      outOf: 2,
    ),
    McqScoreEntry(
      token: 900002,
      name: 'Twin',
      submitted: DateTime(2026, 10, 1, 11),
      correct: 0,
      outOf: 1,
    ),
  ],
);

const _answers = McqStudentAnswers(
  quizName: 'Wudu',
  studentToken: 900001,
  studentName: 'Twin',
  total: 2,
  answered: 2,
  correct: 1,
  answers: [
    McqStudentAnswer(
      questionId: 1,
      questionText: 'First question',
      selectedText: 'Right a',
      correctText: 'Right a',
      isCorrect: true,
    ),
    McqStudentAnswer(
      questionId: 2,
      questionText: 'Second question',
      selectedText: 'Wrong y',
      correctText: 'Right x',
      isCorrect: false,
    ),
  ],
);

void main() {
  // MCQS-R3
  group('McqStudentAnswers.fromJson', () {
    test('reads the quiz, the student and each answer beside the key', () {
      final parsed = McqStudentAnswers.fromJson({
        'quiz': {'id': 3, 'name': 'Wudu'},
        'student': {'token': 900001, 'name': 'Twin'},
        'total': 2,
        'answered': 2,
        'correct': 1,
        'percent': 50.0,
        'responses': [
          {
            'questionId': 2,
            'questionText': 'Second question',
            'selectedText': 'Wrong y',
            'correctText': 'Right x',
            'isCorrect': 0,
          },
        ],
      });

      expect(parsed.studentToken, 900001);
      expect(parsed.studentName, 'Twin');
      expect(parsed.correct, 1);
      expect(parsed.answers.single.isCorrect, isFalse);
      expect(parsed.answers.single.correctText, 'Right x');
    });
  });

  // MCQS-R2
  test('a score row has its token, and an older API copy gives none', () {
    final withToken = McqScoreEntry.fromJson({
      'token': 900001,
      'name': 'Twin',
      'correct': 1,
      'outof': 2,
    });
    final without = McqScoreEntry.fromJson({'name': 'Old', 'outof': 1});

    expect(withToken.token, 900001);
    expect(without.token, isNull);
  });

  // MCQS-R3
  testWidgets('the screen shows the student, the score and each answer with '
      'the correct one, right or wrong by icon and word', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          mcqStudentAnswersProvider((
            quizId: 3,
            token: 900001,
          )).overrideWith((ref) async => _answers),
        ],
        child: const MaterialApp(
          home: McqStudentAnswersScreen(quizId: 3, token: 900001),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Twin'), findsOneWidget);
    expect(find.text('Token 900001'), findsOneWidget);
    expect(find.text('Score 1/2'), findsOneWidget);
    expect(find.text('Second question'), findsOneWidget);
    expect(find.textContaining('Wrong y', findRichText: true), findsOneWidget);
    expect(find.textContaining('Right x', findRichText: true), findsOneWidget);
    expect(find.text('Question 1: Right'), findsOneWidget);
    expect(find.text('Question 2: Wrong'), findsOneWidget);
    expect(find.byIcon(Icons.check_circle), findsOneWidget);
    expect(find.byIcon(Icons.cancel), findsOneWidget);
  });

  testWidgets('a failed load shows the error and Retry', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          mcqStudentAnswersProvider((
            quizId: 3,
            token: 900001,
          )).overrideWith((ref) async => throw Exception('boom')),
        ],
        child: const MaterialApp(
          home: McqStudentAnswersScreen(quizId: 3, token: 900001),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Retry'), findsOneWidget);
  });

  // MCQS-R7
  testWidgets('tapping a student in the scores opens that student by token', (
    tester,
  ) async {
    final router = GoRouter(
      initialLocation: '/scores',
      routes: [
        GoRoute(
          path: '/scores',
          builder: (_, _) => const McqScoresScreen(classId: 1, quizId: 3),
        ),
        GoRoute(
          path: '/classes/:classId/mcq/manage/:quizId/scores/:token',
          builder: (_, state) =>
              Text('opened ${state.pathParameters['token']}'),
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        overrides: [mcqScoresProvider(3).overrideWith((ref) async => _scores)],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Twin').last);
    await tester.pumpAndSettle();

    expect(find.text('opened 900002'), findsOneWidget);
  });
}
