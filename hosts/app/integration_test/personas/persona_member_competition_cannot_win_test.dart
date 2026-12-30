import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: who cannot win or enter a quiz of our own (#199). A visitor
/// opens a quiz's rules and then the quiz, signs in and is back on it; as a
/// recent winner the member takes part and is not drawn; a quiz that excludes
/// their country says so. Relies on db/synthetic/patrol-competition.sql.
const _recent =
    "Congratulations on your recent win! You're welcome to take part and see "
    "your score. So that prizes reach more people, you're not in the draw this "
    'time.';

void main() {
  patrolAppTest('a recent winner and an excluded country are told why', (
    $,
  ) async {
    await ApiClient().clearTokens();
    await refreshHome($);
    await pushRoute($, '/quiz/9006/rules');
    await still($, find.text('Rules of Patrol recent winner quiz'));
    await goBack($);

    await pushRoute($, '/quiz/9006/1');
    await signInOnLoginScreen($, Persona.member);
    await still($, find.text(_recent));
    await tapKey($, 'quiz-start');
    await answer($);
    await tapKey($, 'quiz-send');
    await still($, find.text('You scored 3 out of 3.'));
    // The link brought the member here through sign-in: the way out is Home.
    await $(find.byTooltip('Home')).tap();
    await settle($);

    await pushRoute($, '/quiz/9007/1');
    await still(
      $,
      find.textContaining("We're sorry, you can't enter this quiz."),
    );
    expect(find.textContaining('entries from India.'), findsOneWidget);
    expect(find.byKey(const Key('quiz-start')), findsNothing);
    await goBack($);
    await signOut($);

    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await openQuiz($, 'Patrol recent winner quiz');
    // The quiz ends now, so that it can be drawn.
    await typeInto($, 'competition-ends', indiaTime(Duration.zero));
    await tapKey($, 'competition-save');
    await show($, find.text('Saved.'));
    await tapKey($, 'competition-run');
    await still($, find.textContaining('won recently'));
    await tapKey($, 'run-draw');
    await still($, find.text('First: 3 of 3 drawn'));
    expect(find.textContaining('Persona Member, Pune'), findsNothing);
  });
}
