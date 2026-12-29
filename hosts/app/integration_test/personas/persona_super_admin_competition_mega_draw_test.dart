import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: the draws of a Mega quiz (#199). The overall winners are
/// not offered before every episode has winners; drawing again replaces only
/// the latest episode's. Relies on db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('the daily and overall draws of a Mega quiz', ($) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await openQuiz($, 'Patrol Mega draw quiz');
    await tapKey($, 'competition-run');

    await still(
      $,
      find.text('They can be drawn once every episode has winners.'),
    );
    expect(find.byKey(const Key('run-draw-mega')), findsNothing);
    expect(find.byKey(const Key('run-draw-student')), findsNothing);

    await tapKey($, 'run-draw');
    await still($, find.textContaining('Episode 1: 8 passed so far.'));
    await tapKey($, 'run-confirm');
    await still($, find.byKey(const Key('run-show-episode-3')));
    final before = _winners($);
    expect(before, hasLength(3));

    await tapKey($, 'run-draw-again');
    await still($, find.text('The winners of episode 3 are replaced.'));
    await tapKey($, 'run-confirm');
    final after = _winners($);
    expect(after.sublist(0, 2), before.sublist(0, 2));
    await still($, find.textContaining('Episode 3: 3 questions'));

    await tapKey($, 'run-draw-mega');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-draw-student');
    await tapKey($, 'run-confirm');
    await still($, find.textContaining('TSR student winner: '));
    await tapKey($, 'run-show-overall');
    await reveal($, 2);
    await reveal($, 1);
    expect(find.text('Mega Prize Winner'), findsOneWidget);
    expect(find.text('TSR Student Prize Winner'), findsOneWidget);
  });
}

/// The daily winners' lines of the run screen, in episode order.
List<String> _winners(PatrolIntegrationTester $) => [
  for (final element
      in find
          .textContaining(RegExp(r'^Entrant \d+, Pune, India \(931\d{3}\)$'))
          .evaluate())
    (element.widget as Text).data!,
];
