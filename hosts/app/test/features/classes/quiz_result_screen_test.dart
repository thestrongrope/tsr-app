import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/providers.dart';
import 'package:the_strong_rope/features/classes/screens/quiz_result_screen.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

Future<void> _pump(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
        quizDetailProvider(5).overrideWith(
          (ref) async =>
              const Quiz(id: 5, code: 'Q1', name: 'Wudu basics', classId: 1),
        ),
        quizScoreProvider(5).overrideWith(
          (ref) async => const QuizSubmitResponse(
            total: 4,
            answered: 4,
            correct: 3,
            percent: 75,
            responses: [],
          ),
        ),
      ],
      child: const MaterialApp(home: QuizResultScreen(quizId: 5)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the result is a centred column on a wide window', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true);

    expect(find.text('Wudu basics'), findsOneWidget);
    expectInCentredColumn(tester, find.byType(SingleChildScrollView));
  });

  testWidgets('the result is full width on a tablet', (tester) async {
    await _pump(tester, widePlatform: false);

    expect(find.text('Wudu basics'), findsOneWidget);
    expectWiderThanColumn(tester, find.byType(SingleChildScrollView));
  });
}
