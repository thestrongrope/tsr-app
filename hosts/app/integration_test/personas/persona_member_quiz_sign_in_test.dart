import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: the quiz link is behind a sign-in.
///
/// Relies on db/synthetic/patrol-quiz-winners.sql, which tools/patrol-lane.sh
/// puts in Live mode for this journey only, so that a guest sees the banner.
/// The quiz link itself is not tapped: it leaves the app.
void main() {
  patrolAppTest('a guest signs in from the quiz banner to get the link', (
    $,
  ) async {
    await $(
      'Sign in to take part',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    expect(find.text('Sign in to take part in the quiz.'), findsOneWidget);
    expect(find.text('Quiz Link'), findsNothing);
    expect(find.bySemanticsLabel('Open the quiz of episode 1'), findsNothing);

    await $('Sign in to take part').tap();
    await signInOnLoginScreen($, Persona.member);

    await $('Quiz Link').waitUntilVisible(timeout: const Duration(seconds: 30));
    expect(find.text('Sign in to take part'), findsNothing);
    expect(find.bySemanticsLabel('Open the quiz of episode 1'), findsOneWidget);
  });
}
