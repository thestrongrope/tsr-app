import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../harness/quiz_admin_elsewhere.dart';
import '../screens/competition_screen.dart';

/// Persona journey: closing all entries (#199). Entries are closed while a
/// member answers: the member is told and keeps the answers, and sends once
/// they are open again. The quiz admin then closes them on the run screen,
/// draws, and opens them again. Relies on db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('all entries are closed and opened again', ($) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.member);
    await openTab($, 'Home');
    await refreshHome($);
    await tapKey($, 'quiz-banner-action');
    await tapKey($, 'quiz-start');
    await answer($);
    final elsewhere = await QuizAdminElsewhere.signIn();
    await elsewhere.setEntries(_quiz, open: false);
    // The open quiz is read again every 30 seconds.
    await Future<void>.delayed(const Duration(seconds: 32));
    await settle($);
    await still($, find.text('This quiz has closed.'));
    await still($, find.byKey(const Key('quiz-send')));
    await tapKey($, 'quiz-send');
    await still($, find.byKey(const Key('quiz-message')));
    expect(await elsewhere.entries(_quiz), 3);

    await elsewhere.setEntries(_quiz, open: true);
    await tapKey($, 'quiz-send');
    await still($, find.text('You scored 3 out of 3.'));
    await goBack($);
    await signOut($);

    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await openQuiz($, 'Patrol closing entries quiz');
    await tapKey($, 'competition-run');
    await tapKey($, 'run-close');
    await still($, find.textContaining('4 entries have been made.'));
    await tapKey($, 'run-confirm');
    await still($, find.byKey(const Key('run-closed')));
    await tapKey($, 'run-draw');
    await still($, find.text('First: 1 of 1 drawn'));
    await tapKey($, 'run-open');
    await still($, find.textContaining('the winners already drawn stay.'));
    await tapKey($, 'run-confirm');
    await still($, find.byKey(const Key('run-close')));
    expect(find.byKey(const Key('run-closed')), findsNothing);
  });
}

const _quiz = 9024;
