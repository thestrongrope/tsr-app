import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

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
    // The iOS keychain outlives a reinstall, so the previous journey's bearer
    // may still be sent although the app is signed out.
    await ApiClient().clearTokens();
    await refreshHome($);

    await $(
      'Sign in to take part',
    ).waitUntilExists(timeout: const Duration(seconds: 30));
    expect(find.text('Sign in to take part in the quiz.'), findsOneWidget);
    expect(find.text('Quiz Link'), findsNothing);
    expect(find.bySemanticsLabel('Open the quiz of episode 1'), findsNothing);

    await $('Sign in to take part').scrollTo();
    await $('Sign in to take part').tap();
    await signInOnLoginScreen($, Persona.member);

    await $('Quiz Link').waitUntilExists(timeout: const Duration(seconds: 30));
    expect(find.text('Sign in to take part'), findsNothing);
    expect(find.bySemanticsLabel('Open the quiz of episode 1'), findsOneWidget);
  });
}
