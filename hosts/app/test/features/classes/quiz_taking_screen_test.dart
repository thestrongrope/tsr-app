import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/providers.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/quiz_taking_screen.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

class _QuizRepository extends ClassesRepository {
  @override
  Future<Quiz> getQuizDetail(int quizId) async =>
      Quiz(id: quizId, code: 'Q1', name: 'Wudu basics', classId: 1);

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
      QuizQuestion(id: 1, text: 'Which water?', options: ['Najis', 'Pure']),
    ],
  );
}

Future<void> _pump(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
        classesRepositoryProvider.overrideWithValue(_QuizRepository()),
      ],
      child: const MaterialApp(home: QuizTakingScreen(quizId: 5)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('a question is a centred column on a wide window', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true);

    expect(find.text('Which water?'), findsOneWidget);
    expectInCentredColumn(tester, find.byType(SingleChildScrollView));
  });

  testWidgets('a question is full width on a tablet', (tester) async {
    await _pump(tester, widePlatform: false);

    expect(find.text('Which water?'), findsOneWidget);
    expectWiderThanColumn(tester, find.byType(SingleChildScrollView));
  });
}
