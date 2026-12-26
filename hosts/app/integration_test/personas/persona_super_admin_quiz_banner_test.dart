import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a Mega quiz between two episodes, on the Home banner.
///
/// Relies on db/synthetic/patrol-quiz-winners.sql, which tools/patrol-lane.sh
/// reset-personas loads: episode 1 ended a day ago and episode 2 starts in a
/// day, in UAT mode, which only a quiz admin sees. The links are not tapped:
/// they leave the app (test/features/grand_quiz/grand_quiz_banner_test.dart
/// checks the address each one opens).
void main() {
  patrolAppTest('between episodes the banner opens only what has started', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    await refreshHome($);

    await $('MEGA QUIZ').waitUntilVisible(timeout: const Duration(seconds: 30));
    expect(find.text('1/2 completed'), findsOneWidget);
    expect(find.text('Quiz Link'), findsOneWidget);
    expect(find.bySemanticsLabel('Open the quiz of episode 1'), findsOneWidget);
    expect(find.bySemanticsLabel('Open the quiz of episode 2'), findsNothing);
  });
}
