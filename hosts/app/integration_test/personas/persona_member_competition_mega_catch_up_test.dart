import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a Mega quiz with a missed episode and one without
/// questions (#199). The member below the minimum sees what is needed, answers
/// the missed episode and reaches it; the episode without questions is not
/// ready for them, and the quiz admin is warned. Relies on
/// db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('a missed episode is answered later, an empty one warns', (
    $,
  ) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.member);
    await openTab($, 'Home');
    await refreshHome($);
    await tapKey($, 'quiz-banner-action');
    await still(
      $,
      find.text(
        'You have passed 1 of 3 episodes. 2 are needed for the overall prizes.',
      ),
    );
    await still(
      $,
      find.text('The questions of this episode are not ready yet.'),
    );

    await tapKey($, 'quiz-episode-2');
    await still($, find.byKey(const Key('quiz-start')));
    await tapKey($, 'quiz-start');
    await answer($);
    await tapKey($, 'quiz-send');
    await still($, find.text('You scored 3 out of 3.'));
    await tapKey($, 'quiz-episodes');
    await still($, find.textContaining('You have passed 2 of 3 episodes.'));
    await goBack($);
    await signOut($);

    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    // The quiz's row in the list, with its warning under it.
    await still($, find.text('Patrol Mega catch-up quiz'));
    expect(find.textContaining('Episode 3 has no questions.'), findsOneWidget);
    await openQuiz($, 'Patrol Mega catch-up quiz');
    await tapKey($, 'competition-run');
    await still($, find.textContaining('Episode 3 has no questions.'));
    await still($, find.textContaining('Episode 3: 0 questions'));
  });
}
