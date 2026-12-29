import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/grand_quiz/widgets/grand_quiz_banner.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a whole Grand quiz of our own (#199). The quiz admin is
/// refused for an unfinished one, tries the ready one in testing, clears the
/// test entry and makes it live; a visitor finds it on Home, a member
/// registers by signing in, takes it and sees the result; the admin ends it,
/// draws and shows the winners. Relies on db/synthetic/patrol-competition.sql.
/// The start is set a few minutes ahead while the journey runs, so that the
/// member sees the quiz before and after it starts.
void main() {
  patrolAppTest('a whole Grand quiz, from testing to its winner', ($) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await _refused($);
    final start = await _tryClearAndGoLive($);
    await signOut($);
    await _visitorAndMember($, start);
    await signOut($);
    await _endAndDraw($);
  });
}

const _title = 'Patrol Grand quiz';
final _banner = find.byType(GrandQuizBanner);
const _wait = Duration(seconds: 30);

Future<void> _refused(PatrolIntegrationTester $) async {
  await openQuiz($, 'Patrol unfinished quiz');
  await tapKey($, 'competition-run');
  await tapKey($, 'run-make-live');
  await tapKey($, 'run-confirm');
  await still($, find.textContaining('This quiz cannot be made live yet.'));
  expect(
    find.textContaining('Set the day registration opens.'),
    findsOneWidget,
  );
  expect(find.textContaining('Add at least one question.'), findsOneWidget);
  await goBack($);
  await goBack($);
}

/// Answers when the quiz starts.
Future<DateTime> _tryClearAndGoLive(PatrolIntegrationTester $) async {
  await openQuiz($, _title);
  await tapKey($, 'competition-run');
  await tapKey($, 'run-try');
  await tapKey($, 'quiz-start');
  await answer($);
  await tapKey($, 'quiz-send');
  await still($, find.text('Your entry was received.'));
  await goBack($);
  await still($, find.text('Entries: 1, passed: 1, can win: 1'));
  await tapKey($, 'run-clear');
  await tapKey($, 'run-confirm');
  await still($, find.text('Entries: 0, passed: 0, can win: 0'));
  await goBack($);

  const ahead = Duration(minutes: 4);
  final start = DateTime.now().add(ahead);
  await typeInto($, 'competition-start-0', indiaTime(ahead));
  await tapKey($, 'competition-save');
  await show($, find.text('Saved.'));
  await tapKey($, 'competition-run');
  await tapKey($, 'run-make-live');
  await still($, find.textContaining('all members get a notification'));
  await tapKey($, 'run-confirm');
  await still($, find.text('This quiz is live.'));
  await goBack($);
  await goBack($);
  return start;
}

Future<void> _visitorAndMember(
  PatrolIntegrationTester $,
  DateTime start,
) async {
  // Signed out, before the start: the banner and the rules.
  await openTab($, 'Home');
  await refreshHome($);
  expect(find.text('Sign in to take part'), findsOneWidget);
  await still($, _banner);
  expect(find.text(_title), findsOneWidget);
  expect(find.textContaining('Sign in to register.'), findsOneWidget);
  await tapKey($, 'quiz-banner-rules');
  await still($, find.text('Rules of $_title'));
  expect(find.text('Taking part'), findsOneWidget);
  await goBack($);

  await show($, find.text('Sign in to take part'));
  await $('Sign in to take part').tap();
  await signInOnLoginScreen($, Persona.member);
  await openTab($, 'Home');
  await refreshHome($);
  expect(find.textContaining("You're Registered!"), findsOneWidget);
  await still($, _banner);
  expect(find.textContaining('The quiz starts on'), findsOneWidget);

  // Once it has started, one tap on the banner reaches the quiz.
  final open = find.text('Open the quiz');
  await Future<void>.delayed(
    start.difference(DateTime.now()) + const Duration(seconds: 5),
  );
  for (var i = 0; i < 6 && open.evaluate().isEmpty; i++) {
    await refreshHome($);
    if (open.evaluate().isEmpty) {
      await Future<void>.delayed(const Duration(seconds: 15));
    }
  }
  expect(open, findsOneWidget);
  await still($, _banner);
  await show($, find.text(_title));
  await $(_title).tap();
  await settle($);
  await still($, find.byKey(const Key('quiz-start')));
  await tapKey($, 'quiz-start');
  await answer($, ['A', 'B', 'A']);
  await tapKey($, 'quiz-send');
  await still($, find.text('You scored 2 out of 3.'));
  await show($, find.text('Correct answer: Answer C'));
  await still($, find.text('Correct answer: Answer C'));
  await goBack($);
  await show($, find.text(_title));
  await $(_title).tap();
  await settle($);
  await still($, find.text('You scored 2 out of 3.'));
  expect(find.byKey(const Key('quiz-start')), findsNothing);
  await goBack($);
}

Future<void> _endAndDraw(PatrolIntegrationTester $) async {
  await $('Sign in to take part').waitUntilExists(timeout: _wait);
  await signInAs($, Persona.superAdmin);
  await openQuizAdmin($);
  await openQuiz($, _title);
  await tapKey($, 'competition-run');
  await still($, find.text('Entries: 1, passed: 1, can win: 1'));
  await goBack($);
  await typeInto($, 'competition-ends', indiaTime(Duration.zero));
  await tapKey($, 'competition-save');
  await show($, find.text('Saved.'));
  await tapKey($, 'competition-run');
  await tapKey($, 'run-draw');
  await still($, find.textContaining('Persona Member, Pune, India'));
  expect(find.textContaining('1 prize stays undrawn'), findsOneWidget);
  await tapKey($, 'run-show');
  await reveal($, 1);
  expect(find.textContaining('Persona Member'), findsOneWidget);
}
