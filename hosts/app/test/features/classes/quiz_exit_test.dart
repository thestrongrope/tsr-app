import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/classes/models/quiz.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/quiz_taking_screen.dart';

class _QuizRepository implements ClassesRepository {
  _QuizRepository({this.detailFailure});

  /// Thrown by the quiz detail call, when set.
  final Object? detailFailure;

  @override
  Future<Quiz> getQuizDetail(int quizId) async {
    if (detailFailure case final failure?) throw failure;
    return Quiz(id: quizId, code: 'Q1', name: 'Week 1', classId: 1);
  }

  @override
  Future<QuizQuestionsResponse> getQuizQuestions(
    int quizId, {
    int page = 1,
    int pageSize = 20,
  }) async => const QuizQuestionsResponse(
    total: 1,
    page: 1,
    pageSize: 20,
    items: [
      QuizQuestion(id: 1, text: 'Question one', options: ['A', 'B']),
    ],
  );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

GoRouter _router(String initialLocation) => GoRouter(
  initialLocation: initialLocation,
  routes: [
    GoRoute(path: '/home', builder: (_, _) => const Text('Home screen')),
    GoRoute(
      path: '/start',
      builder: (context, _) => TextButton(
        onPressed: () => context.push('/quizzes/7'),
        child: const Text('Open quiz'),
      ),
    ),
    GoRoute(
      path: '/quizzes/:quizId',
      builder: (_, state) =>
          QuizTakingScreen(quizId: int.parse(state.pathParameters['quizId']!)),
    ),
  ],
);

Future<void> _exitQuiz(WidgetTester tester) async {
  await tester.tap(find.byIcon(Icons.close));
  await tester.pumpAndSettle();
  await tester.tap(find.text('Exit'));
  await tester.pumpAndSettle();
}

Widget _app(GoRouter router, {_QuizRepository? repository}) => ProviderScope(
  overrides: [
    classesRepositoryProvider.overrideWithValue(
      repository ?? _QuizRepository(),
    ),
  ],
  child: MaterialApp.router(routerConfig: router),
);

void main() {
  testWidgets(
    'Exit on a quiz opened from a link, with nothing under it, goes Home',
    (tester) async {
      await tester.pumpWidget(_app(_router('/quizzes/7')));
      await tester.pumpAndSettle();
      expect(find.text('Question one'), findsOneWidget);

      await _exitQuiz(tester);

      expect(tester.takeException(), isNull);
      expect(find.text('Home screen'), findsOneWidget);
    },
  );

  testWidgets('Exit on a quiz opened from a screen goes back to it', (
    tester,
  ) async {
    await tester.pumpWidget(_app(_router('/start')));
    await tester.tap(find.text('Open quiz'));
    await tester.pumpAndSettle();
    expect(find.text('Question one'), findsOneWidget);

    await _exitQuiz(tester);

    expect(find.text('Open quiz'), findsOneWidget);
  });

  testWidgets(
    'a quiz that cannot be loaded says so with Retry instead of crashing',
    (tester) async {
      final repository = _QuizRepository(
        detailFailure: const ApiException('Not authenticated', 401),
      );
      await tester.pumpWidget(
        _app(_router('/quizzes/7'), repository: repository),
      );
      await tester.pumpAndSettle();

      expect(tester.takeException(), isNull);
      expect(find.text('Retry'), findsOneWidget);
      expect(find.text('Loading Quiz...'), findsNothing);
    },
  );
}
