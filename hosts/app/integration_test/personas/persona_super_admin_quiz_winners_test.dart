import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/quiz_winners_screen.dart';

/// Persona journey: the super admin draws the daily quiz winners and reveals
/// them (the winners reveal, #674).
///
/// Relies on db/synthetic/patrol-quiz-winners.sql, which tools/patrol-lane.sh
/// reset-personas loads: a Mega quiz on day 1 with three invented participants
/// in episode 1, prizes of 2 and 1 winners, and nothing drawn. The draw writes
/// only to the lane's database (the settings name no sheet, so nothing is
/// published); the next reset removes the winners again.
const _firstPrize = 1;
const _secondPrize = 2;

void main() {
  patrolAppTest('super admin draws the daily winners and reveals them', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    final admin = AdminSurfaceScreenObject($);
    final quiz = QuizWinnersScreenObject($);
    await refreshHome($);

    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.quizAdminCard.scrollTo();
    await admin.quizAdminCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.quizAdminTitle.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );

    // Nothing drawn yet: the count is 0 and no reveal is offered.
    await quiz.generateDaily.scrollTo();
    expect(
      find.text('Daily winners drawn for 0 of 2 episodes.'),
      findsOneWidget,
    );
    expect(quiz.revealEpisode(1), findsNothing);

    // Only episode 1 has participants. The count line is on screen before the
    // draw too, so wait for the new count, not for the line.
    await quiz.generateDaily.tap();
    await $(
      'Daily winners drawn for 1 of 2 episodes.',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    await quiz.revealEpisode(1).scrollTo();
    expect(find.text('Reveal daily winners, episode 1'), findsOneWidget);
    await quiz.revealEpisode(1).tap();
    await quiz.revealTitle.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
    expect(
      ((quiz.revealTitle.evaluate().single.widget) as Text).data,
      'SYNTHETIC MEGA QUIZ',
    );
    expect(
      ((quiz.revealHeading.evaluate().single.widget) as Text).data,
      'Daily winners, episode 1',
    );

    // One prize at a time: the reveal is a lazy list, so a prize's rows exist
    // only while it is on screen.
    final tokens = <String>{};
    for (final (prize, count) in [(_secondPrize, 1), (_firstPrize, 2)]) {
      await quiz.revealButton(prize).scrollTo();
      expect(quiz.rowCount(prize), count, reason: 'rows of prize $prize');

      // Before the reveal every row shows its rank and blank cells.
      for (var index = 0; index < count; index++) {
        final cells = quiz.rowTexts(prize, index);
        expect(cells.first, '${index + 1}', reason: 'rank: $cells');
        expect(
          cells.skip(1).every((text) => text.trim().isEmpty),
          isTrue,
          reason: 'prize $prize row $index is covered: $cells',
        );
      }

      await quiz.revealButton(prize).tap();

      // The scramble takes three seconds; wait until every row is uncovered.
      for (var index = 0; index < count; index++) {
        await _untilUncovered(quiz, prize, index, $);
        final cells = quiz.rowTexts(prize, index);
        expect(
          RegExp(r'^\d+$').hasMatch(cells[1]),
          isTrue,
          reason: 'token: $cells',
        );
        expect(cells[2], startsWith('Persona '), reason: 'name: $cells');
        expect(cells[3], 'Mumbai, India', reason: 'city: $cells');
        tokens.add(cells[1]);
      }
    }
    expect(tokens.length, 3, reason: 'the three invented participants won');

    // A used button is dead: tapping it again changes nothing.
    final before = quiz.rowTexts(_firstPrize, 0);
    await quiz.revealButton(_firstPrize).tap();
    await $.pump(const Duration(milliseconds: 500));
    expect(quiz.rowTexts(_firstPrize, 0), before);

    await quiz.revealClose.tap();
    await quiz.drawnSummary.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
  });
}

/// Pumps until the row's token cell holds a whole number (the scramble is
/// over) or the limit passes.
Future<void> _untilUncovered(
  QuizWinnersScreenObject quiz,
  int prize,
  int index,
  PatrolIntegrationTester $,
) async {
  for (var i = 0; i < 40; i++) {
    final cells = quiz.rowTexts(prize, index);
    if (cells.length > 3 &&
        RegExp(r'^\d+$').hasMatch(cells[1]) &&
        cells[3].trim().isNotEmpty) {
      return;
    }
    await $.pump(const Duration(milliseconds: 500));
  }
}
