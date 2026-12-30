import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/screens/quiz_winners_reveal_screen.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: the winners of a quiz of our own (#199). Draws among 30
/// entries, draws again, shows them prize by prize; then a quiz with too few
/// who passed says which prizes stay undrawn. Relies on
/// db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('the winners are drawn, drawn again and shown', ($) async {
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);

    await openQuiz($, 'Patrol ended quiz');
    await tapKey($, 'competition-run');
    await still($, find.text('Entries: 30, passed: 23, can win: 23'));
    await tapKey($, 'run-draw');
    await still($, find.text('First: 1 of 1 drawn'));
    await still($, find.text('Third: 5 of 5 drawn'));
    await tapKey($, 'run-draw-again');
    await still($, find.text('All winners of this quiz are replaced.'));
    await tapKey($, 'run-confirm');
    await still($, find.text('First: 1 of 1 drawn'));
    await tapKey($, 'run-show');
    for (final prize in [3, 2, 1]) {
      await reveal($, prize);
    }
    expect(find.byType(QuizWinnersRevealScreen), findsOneWidget);
    await tapKey($, 'reveal-close');
    await goBack($);
    await goBack($);

    await openQuiz($, 'Patrol few winners quiz');
    await tapKey($, 'competition-run');
    await tapKey($, 'run-draw');
    await still(
      $,
      find.text(
        '3 prizes stay undrawn: of 4 entries, 2 passed and 2 can win, '
        'and nobody wins twice.',
      ),
    );
    await still($, find.text('First: 2 of 5 drawn'));
  });
}
