import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_scores_screen.dart';

import '../reports/card_columns_expect.dart';

final _scores = McqScoresResponse(
  quizId: 3,
  quizName: 'Wudu',
  items: [
    McqScoreEntry(
      name: 'Alpha',
      submitted: DateTime(2026, 10, 1, 10),
      correct: 4,
      outOf: 5,
    ),
    McqScoreEntry(
      name: 'Bravo',
      submitted: DateTime(2026, 10, 1, 11),
      correct: 2,
      outOf: 5,
    ),
  ],
);

Future<void> _open(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
        mcqScoresProvider(3).overrideWith((ref) async => _scores),
      ],
      child: const MaterialApp(home: McqScoresScreen(classId: 1, quizId: 3)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  namesTests();

  // LAYOUT-R10
  testWidgets('a wide window shows the score cards side by side', (
    tester,
  ) async {
    await _open(tester, widePlatform: true);

    expect(find.text('2 submitted'), findsOneWidget);
    expectSideBySide(tester, find.text('Alpha'), find.text('Bravo'));
  });

  testWidgets('a tablet keeps one column', (tester) async {
    await _open(tester, widePlatform: false);

    expectStacked(tester, find.text('Alpha'), find.text('Bravo'));
  });
}

// NAMES-R1, NAMES-R3
void namesTests() {
  testWidgets('two students of one name are two rows, each with its token', (
    tester,
  ) async {
    final scores = McqScoresResponse(
      quizId: 3,
      quizName: 'Wudu',
      items: [
        McqScoreEntry(
          token: 900001,
          name: 'Same Name',
          submitted: DateTime(2026, 10, 1, 10),
          correct: 4,
          outOf: 5,
        ),
        McqScoreEntry(
          token: 900002,
          name: 'Same Name',
          submitted: DateTime(2026, 10, 1, 11),
          correct: 2,
          outOf: 5,
        ),
      ],
    );
    useDesktopWindow(tester);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [mcqScoresProvider(3).overrideWith((ref) async => scores)],
        child: const MaterialApp(home: McqScoresScreen(classId: 1, quizId: 3)),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Same Name'), findsNWidgets(2));
    expect(find.text('Token 900001'), findsOneWidget);
    expect(find.text('Token 900002'), findsOneWidget);
  });
}
