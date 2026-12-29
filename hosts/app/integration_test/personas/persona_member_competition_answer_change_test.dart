import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a correct answer changed after a member entered (#199). The
/// member sees 1 of 3; the quiz admin changes a correct option, is asked, and
/// the member sees 2 of 3. Relies on db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('a changed correct answer changes a member\'s score', (
    $,
  ) async {
    await signInAs($, Persona.member);
    await _score($, 'You scored 1 out of 3.');
    await signOut($);

    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await openQuiz($, 'Patrol open quiz');
    await tapKey($, 'competition-questions-0');
    // The member answered the second question with C.
    await tapKey($, 'question-1-correct-2');
    await tapKey($, 'question-save');
    await still($, find.textContaining('1 member has entered.'));
    await tapKey($, 'question-confirm');
    await still($, find.text('Saved.'));
    await goBack($);
    await goBack($);
    await signOut($);

    await signInAs($, Persona.member);
    await _score($, 'You scored 2 out of 3.');
  });
}

Future<void> _score(PatrolIntegrationTester $, String score) async {
  await openTab($, 'Home');
  await refreshHome($);
  await show($, find.text('Open the quiz'));
  await $('Open the quiz').tap();
  await settle($);
  await still($, find.text(score));
}
