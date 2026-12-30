import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a quiz admin (the super admin, who holds `quiz:admin` by
/// role) prepares a Grand quiz and a Mega quiz of two episodes on our own
/// platform (#199) until nothing is missing in either. Writes quizzes in
/// testing only, which members never see; the lane is reset before each run.
void main() {
  patrolAppTest('a quiz admin prepares a Grand and a Mega quiz', ($) async {
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);

    await tapKey($, 'competition-new-grand');
    await typeInto($, 'competition-title', 'Patrol Grand quiz');
    await typeInto($, 'competition-registration', '2027-01-01 09:00');
    await typeInto($, 'competition-start-0', '2027-01-02 21:00');
    await typeInto($, 'competition-ends', '2027-01-02 22:30');
    await addPrize($);
    await tapKey($, 'competition-save');
    await _addQuestion($);
    await _expectComplete($);
    await goBack($);

    await tapKey($, 'competition-new-mega');
    await typeInto($, 'competition-title', 'Patrol Mega quiz');
    await typeInto($, 'competition-registration', '2027-02-01 09:00');
    await typeInto($, 'competition-ends', '2027-02-10 21:00');
    await tapKey($, 'competition-add-episode');
    await typeInto($, 'competition-start-0', '2027-02-02 21:00');
    await typeInto($, 'competition-start-1', '2027-02-03 21:00');
    await typeInto($, 'competition-daily-winners', '2');
    await tapKey($, 'competition-save');
    await _addQuestion($);
    await _expectComplete($);
    await goBack($);

    await show($, find.text('Patrol Grand quiz'));
    expect(find.text('Patrol Mega quiz'), findsOneWidget);
  });
}

/// One question for the first episode, then back to the quiz.
Future<void> _addQuestion(PatrolIntegrationTester $) async {
  await show($, find.text('Saved.'));
  await tapKey($, 'competition-questions-0');
  await typeQuestion($);
  await tapKey($, 'question-save');
  await still($, find.text('Saved.'));
  await goBack($);
}

Future<void> _expectComplete(PatrolIntegrationTester $) async {
  await still($, find.text('Nothing is missing. This quiz is in testing.'));
}
