import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/grand_quiz/widgets/grand_quiz_banner.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a whole Mega quiz of our own (#199). The quiz admin tries
/// it in testing, clears the test entry and makes it live; a member answers
/// episode 1, and episodes 2 and 3 after episode 3 has started; the daily
/// winners are drawn, then the Mega and the TSR student winners. Five invented
/// students pass every episode as it goes live
/// (db/synthetic/patrol-competition.sql), so who wins is drawn by chance.
void main() {
  patrolAppTest('a whole Mega quiz, from testing to its winners', ($) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.superAdmin);
    final start = await _tryClearAndGoLive($);
    await signOut($);
    await _memberAnswersTheFirst($);
    await signOut($);
    await _drawDaily($, 'the draw after episode 1');
    await signOut($);
    await _memberCatchesUp($, start);
    await signOut($);
    await _drawDaily($, 'the draw after episodes 2 and 3');
    await _drawOverall($);
  });
}

const _title = 'Patrol Mega quiz';

Future<void> _openRun(PatrolIntegrationTester $) async {
  await openQuizAdmin($);
  await openQuiz($, _title);
  await tapKey($, 'competition-run');
}

/// Answers when the last episode starts.
Future<DateTime> _tryClearAndGoLive(PatrolIntegrationTester $) async {
  await _openRun($);
  await tapKey($, 'run-try');
  await still($, find.byKey(const Key('quiz-progress')));
  await tapKey($, 'quiz-episode-1');
  await tapKey($, 'quiz-start');
  await answer($);
  await tapKey($, 'quiz-send');
  await still($, find.text('Your entry was received.'));
  await tapKey($, 'quiz-episodes');
  await still($, find.text('You scored 3 out of 3: passed'));
  await goBack($);
  await still($, find.text('Entries: 1, passed: 1, can win: 1'));
  await tapKey($, 'run-clear');
  await tapKey($, 'run-confirm');
  await still($, find.text('Entries: 0, passed: 0, can win: 0'));
  await goBack($);

  const second = Duration(minutes: 4);
  const third = Duration(minutes: 5);
  final start = DateTime.now().add(third);
  await still($, find.byKey(const Key('competition-daily-winners')));
  await typeInto($, 'competition-start-1', indiaTime(second));
  await typeInto($, 'competition-start-2', indiaTime(third));
  await tapKey($, 'competition-save');
  await show($, find.text('Saved.'));
  await tapKey($, 'competition-run');
  await tapKey($, 'run-make-live');
  await tapKey($, 'run-confirm');
  await still($, find.text('This quiz is live.'));
  await goBack($);
  await goBack($);
  return start;
}

/// From Home, one tap on the banner reaches the episodes.
Future<void> _openFromHome(PatrolIntegrationTester $) async {
  await signInAs($, Persona.member);
  await openTab($, 'Home');
  await refreshHome($);
  await still($, find.byType(GrandQuizBanner));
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

Future<void> _memberAnswersTheFirst(PatrolIntegrationTester $) async {
  await _openFromHome($);
  await still($, find.textContaining('You have passed 0 of 3 episodes.'));
  await show($, find.textContaining('Opens on').first);
  await _answerEpisode($, 1);
  await still($, find.textContaining('You have passed 1 of 3 episodes.'));
  await goBack($);
}

Future<void> _drawDaily(PatrolIntegrationTester $, String when) async {
  await signInAs($, Persona.superAdmin);
  await _openRun($);
  await tapKey($, 'run-draw');
  await still($, find.textContaining('winners already drawn stay.'));
  await tapKey($, 'run-confirm');
  await still($, find.byKey(const Key('run-show-episode-1')));
  await tapKey($, 'run-show-episode-1');
  await reveal($, 1);
  expect(find.text('Daily Prize Winner'), findsOneWidget, reason: when);
  await tapKey($, 'reveal-close');
  await goBack($);
  await goBack($);
}

Future<void> _memberCatchesUp(PatrolIntegrationTester $, DateTime start) async {
  final wait = start.difference(DateTime.now()) + const Duration(seconds: 5);
  if (!wait.isNegative) await Future<void>.delayed(wait);
  await _openFromHome($);
  // Episode 2 is past its day: episode 3 has started.
  await _answerEpisode($, 2);
  await _answerEpisode($, 3);
  await still($, find.textContaining('You have passed 3 of 3 episodes.'));
  await goBack($);
}

/// The last daily draw left the quiz admin on the list of quizzes.
Future<void> _drawOverall(PatrolIntegrationTester $) async {
  await openQuiz($, _title);
  await tapKey($, 'competition-run');
  await still($, find.textContaining('Episode 3: 3 questions'));
  await tapKey($, 'run-draw-mega');
  await still($, find.textContaining('Members can still answer until'));
  await tapKey($, 'run-confirm');
  await still($, find.textContaining('Mega winner: '));
  await tapKey($, 'run-draw-student');
  await tapKey($, 'run-confirm');
  await still($, find.textContaining('TSR student winner: '));
  await tapKey($, 'run-show-overall');
  await reveal($, 2);
  await reveal($, 1);
  expect(find.text('Mega Prize Winner'), findsOneWidget);
  expect(find.text('TSR Student Prize Winner'), findsOneWidget);
}
