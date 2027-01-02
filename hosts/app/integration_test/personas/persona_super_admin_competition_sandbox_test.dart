import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a Mega quiz in testing tried by an invited group (#661).
/// The quiz admin invites the member and the coordinator; an outsider sees
/// nothing; the member misses a day and opens the quiz from the alert; the
/// coordinator, a recent winner, takes part and cannot win; the admin closes
/// the entries, makes the three draws, publishes and clears.
/// Relies on db/synthetic/patrol-competition.sql.
///
/// Assertions are Patrol waits or a thrown `StateError`, never `expect`: a
/// failing `expect` inside a Patrol test hangs until the watchdog without
/// reporting its reason.
const _title = 'Patrol sandbox quiz';
const _mark = 'TEST, prizes are not real';
const _alert = 'You are invited to try a quiz';

void main() {
  patrolAppTest('a quiz in testing, tried by the invited members only', (
    $,
  ) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.superAdmin);
    await _invite($);
    await signOut($);
    await _outsiderSeesNothing($);
    await signOut($);
    await _memberMissesADay($);
    await signOut($);
    await _coordinatorCannotWin($);
    await signOut($);
    await signInAs($, Persona.superAdmin);
    await _closeAndDraw($);
    await _publishAndClear($);
    await signOut($);
    // Signed out, the published page of a quiz in testing does not exist.
    await _findsNoQuiz($, '/quiz/9050/winners');
  });
}

Future<void> _openRun(PatrolIntegrationTester $) async {
  await openQuizAdmin($);
  await openQuiz($, _title);
  await tapKey($, 'competition-run');
}

Future<void> _inviteNamed(PatrolIntegrationTester $, String name) async {
  await typeInto($, 'run-invite-search', name);
  await tapKey($, 'run-invite-find');
  // A recent winner is also named in the list of those left out.
  await show($, find.textContaining('$name (').first);
  await $('Invite').tap();
  await settle($);
  await show($, find.text('Take off').first);
}

Future<void> _invite(PatrolIntegrationTester $) async {
  await _openRun($);
  await _inviteNamed($, 'Persona Member');
  await _inviteNamed($, 'Persona Coordinator');
  await still($, find.textContaining('Persona Coordinator (').first);
  await goBack($);
  await goBack($);
}

Future<void> _findsNoQuiz(PatrolIntegrationTester $, String path) async {
  await pushRoute($, path);
  await still($, find.textContaining('Quiz not found'));
  await goBack($);
}

Future<void> _outsiderSeesNothing(PatrolIntegrationTester $) async {
  await signInAs($, Persona.finance);
  await openTab($, 'Home');
  await refreshHome($);
  if ($(find.textContaining(_mark)).exists) {
    throw StateError('an outsider sees the quiz in testing on Home');
  }
  await _findsNoQuiz($, '/quiz/9050');
  await _findsNoQuiz($, '/quiz/9050/rules');
}

/// From Home, one tap on the marked banner reaches the episodes.
Future<void> _openFromHome(PatrolIntegrationTester $, Persona persona) async {
  await signInAs($, persona);
  await openTab($, 'Home');
  await refreshHome($);
  await still($, find.textContaining(_mark).first);
  await tapKey($, 'quiz-banner-action');
  await show($, find.byKey(const Key('quiz-progress')));
}

Future<void> _answerEpisode(PatrolIntegrationTester $, int number) async {
  await tapKey($, 'quiz-episode-$number');
  await tapKey($, 'quiz-start');
  await answer($);
  await tapKey($, 'quiz-send');
  await still($, find.text('You scored 3 out of 3.'));
  await tapKey($, 'quiz-episodes');
}

/// Episode 2 is the missed day.
Future<void> _memberMissesADay(PatrolIntegrationTester $) async {
  await _openFromHome($, Persona.member);
  await _answerEpisode($, 1);
  await _answerEpisode($, 3);
  await still($, find.textContaining('You have passed 2 of 3 episodes.'));
  await goBack($);

  await pushRoute($, '/notifications');
  await $(_alert).waitUntilVisible();
  await $(_alert).tap();
  await settle($);
  await still($, find.byKey(const Key('quiz-progress')));
  await goBack($);
  await goBack($);
}

Future<void> _coordinatorCannotWin(PatrolIntegrationTester $) async {
  await _openFromHome($, Persona.coordinator);
  await still($, find.textContaining('recent win'));
  await _answerEpisode($, 1);
  await goBack($);
}

Future<void> _closeAndDraw(PatrolIntegrationTester $) async {
  await _openRun($);
  await tapKey($, 'run-close');
  await tapKey($, 'run-confirm');
  await still($, find.text('Entries are closed.'));
  await tapKey($, 'run-draw');
  await tapKey($, 'run-confirm');
  await tapKey($, 'run-show-episode-1');
  await reveal($, 1);
  await tapKey($, 'reveal-close');
  await tapKey($, 'run-draw-mega');
  await tapKey($, 'run-confirm');
  await still($, find.textContaining('Mega winner: '));
  await tapKey($, 'run-draw-student');
  await tapKey($, 'run-confirm');
  await still($, find.textContaining('TSR student winner: '));
}

Future<void> _publishAndClear(PatrolIntegrationTester $) async {
  await tapKey($, 'run-publish');
  await tapKey($, 'run-confirm');
  await tapKey($, 'run-winners-page');
  await still($, find.textContaining(_mark).first);
  await still($, find.text('Mega winner'));
  await goBack($);
  await tapKey($, 'run-clear');
  await tapKey($, 'run-confirm');
  await still($, find.text('Entries: 0, passed: 0, can win: 0'));
  await goBack($);
  await goBack($);
  await goBack($);
}
