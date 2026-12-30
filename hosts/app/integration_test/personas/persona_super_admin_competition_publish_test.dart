import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: publishing the winners of a Grand and of a Mega quiz, and
/// the public page (#199). Relies on db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('the winners are public once published, and not before', (
    $,
  ) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);

    // A Grand quiz: drawn, the page is still empty.
    await openQuiz($, 'Patrol publish Grand quiz');
    await tapKey($, 'competition-run');
    await tapKey($, 'run-draw');
    await still($, find.byKey(const Key('run-publish')));
    expect(find.byKey(const Key('run-winners-page')), findsNothing);
    await pushRoute($, '/quiz/9040/winners');
    await still($, find.text('The winners have not been announced yet.'));
    await goBack($);

    await tapKey($, 'run-publish');
    await still($, find.textContaining('Publish 2 winners?'));
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-winners-page');
    await still($, find.text('Second'));
    expect(_names($), hasLength(2));
    await goBack($);
    await goBack($);
    await goBack($);

    // A Mega quiz: its episodes first.
    await openQuiz($, 'Patrol publish Mega quiz');
    await tapKey($, 'competition-run');
    await tapKey($, 'run-draw');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-publish');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-winners-page');
    await still($, find.text('Episode 1'));
    expect(find.text('Episode 3'), findsOneWidget);
    final old = _names($).first;
    await goBack($);

    // Episode 3 is drawn again: the old name leaves the page at once.
    await tapKey($, 'run-draw-again');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-winners-page');
    await still($, find.text('Episode 2'));
    expect(find.text('Episode 3'), findsNothing);
    expect(find.text(old), findsNothing);
    await goBack($);
    await tapKey($, 'run-publish');
    await tapKey($, 'run-confirm');

    // The overall winners stand above the episodes.
    await tapKey($, 'run-draw-mega');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-draw-student');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-publish');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-winners-page');
    await still($, find.text('Mega winner'));
    expect(find.text('TSR student winner'), findsOneWidget);
    expect(
      $.tester.getTopLeft(find.text('Mega winner')).dy,
      lessThan($.tester.getTopLeft(find.text('Episode 3')).dy),
    );
    await goBack($);
    await goBack($);
    await goBack($);
    await goBack($);

    // Signed out, Home offers the winners of the quiz it shows.
    await openTab($, 'Home');
    await signOut($);
    await refreshHome($);
    await still($, find.byKey(const Key('quiz-banner-winners')));
    await tapKey($, 'quiz-banner-winners');
    await still($, find.text('Second'));
    expect(_names($), hasLength(2));
  });
}

/// The winners' lines of the page, from the top.
List<String> _names(PatrolIntegrationTester $) => [
  for (final element
      in find.textContaining(RegExp(r'^Entrant \d+, Pune, India$')).evaluate())
    (element.widget as Text).data!,
];
