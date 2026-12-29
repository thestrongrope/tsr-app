import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: a quiz admin (the super admin, who holds `quiz:admin` by
/// role) prepares a Grand quiz and a Mega quiz of two episodes on our own
/// platform (#199) until nothing is missing in either. Writes quizzes in
/// testing only, which members never see; the lane is reset before each run.
void main() {
  patrolAppTest('a quiz admin prepares a Grand and a Mega quiz', ($) async {
    await signInAs($, Persona.superAdmin);
    final admin = AdminSurfaceScreenObject($);
    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await _settle($);
    await admin.quizAdminCard.scrollTo();
    await admin.quizAdminCard.tap();
    await _settle($);

    await _tap($, 'competition-new-grand');
    await _type($, 'competition-title', 'Patrol Grand quiz');
    await _type($, 'competition-registration', '2027-01-01 09:00');
    await _type($, 'competition-start-0', '2027-01-02 21:00');
    await _type($, 'competition-ends', '2027-01-02 22:30');
    await _addPrize($);
    await _tap($, 'competition-save');
    await _addQuestion($);
    await _expectComplete($);
    await _back($);

    await _tap($, 'competition-new-mega');
    await _type($, 'competition-title', 'Patrol Mega quiz');
    await _type($, 'competition-registration', '2027-02-01 09:00');
    await _type($, 'competition-ends', '2027-02-10 21:00');
    await _tap($, 'competition-add-episode');
    await _type($, 'competition-start-0', '2027-02-02 21:00');
    await _type($, 'competition-start-1', '2027-02-03 21:00');
    await _addPrize($);
    await _tap($, 'competition-save');
    await _addQuestion($);
    await _expectComplete($);
    await _back($);

    await _show($, find.text('Patrol Grand quiz'));
    expect(find.text('Patrol Mega quiz'), findsOneWidget);
  });
}

Future<void> _settle(PatrolIntegrationTester $) =>
    $.pumpAndSettle(timeout: const Duration(seconds: 30));

/// Scrolls either way until the widget is on screen.
Future<void> _show(PatrolIntegrationTester $, Finder finder) async {
  await $(finder).waitUntilExists(timeout: const Duration(seconds: 30));
  await $.tester.ensureVisible(finder);
  await _settle($);
}

Future<void> _tap(PatrolIntegrationTester $, String key) async {
  await _show($, find.byKey(Key(key)));
  await $(Key(key)).tap();
  await _settle($);
}

Future<void> _type(PatrolIntegrationTester $, String key, String text) async {
  await _show($, find.byKey(Key(key)));
  await $(Key(key)).enterText(text);
  await _settle($);
}

Future<void> _back(PatrolIntegrationTester $) async {
  await $(BackButton).tap();
  await _settle($);
}

Future<void> _addPrize(PatrolIntegrationTester $) async {
  await _tap($, 'competition-add-prize');
  await _type($, 'competition-prize-label-0', 'First');
  await _type($, 'competition-prize-winners-0', '2');
}

/// One question for the first episode, then back to the quiz.
Future<void> _addQuestion(PatrolIntegrationTester $) async {
  await _tap($, 'competition-questions-0');
  await _tap($, 'question-add');
  await _type($, 'question-0-text', 'Which one is correct?');
  await _type($, 'question-0-option-0', 'This one');
  await _type($, 'question-0-option-1', 'That one');
  await _tap($, 'question-0-correct-1');
  await _tap($, 'question-save');
  await _show($, find.text('Saved.'));
  await _back($);
}

Future<void> _expectComplete(PatrolIntegrationTester $) async {
  await _show($, find.text('Nothing is missing. This quiz is in testing.'));
}
