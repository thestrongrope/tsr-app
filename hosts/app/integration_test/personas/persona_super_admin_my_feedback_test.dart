import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a member follows their own feedback (#459,
/// TC-FEEDBACK-E2E-01).
///
/// The super admin sends feedback, starts work on it, closes it with a note,
/// and reads each state in My feedback (one person plays both parts, so the
/// journey signs in once).
///
/// It sends to the persona's own devices only, and only on a synthetic lane.
const _note = 'It is sorted by date in the next version.';

void main() {
  patrolAppTest('a member follows their feedback to its end', ($) async {
    const slow = Duration(seconds: 30);
    final feedback =
        'Patrol: please sort the list by date. '
        '${DateTime.now().millisecondsSinceEpoch}';

    Future<void> back() async {
      await $.tester.binding.handlePopRoute();
      await $.pumpAndSettle(timeout: slow);
    }

    // The newest item is first in both lists; its card is keyed by its id.
    Finder inCard(String text) => find.descendant(
      of: find.ancestor(
        of: find.textContaining(feedback),
        matching: find.byWidgetPredicate((w) => w.key is ValueKey<int>),
      ),
      matching: find.text(text),
    );

    Future<void> expectMine(String state) async {
      await pushRoute($, '/my-feedback');
      await $(inCard(state)).waitUntilVisible(timeout: slow);
    }

    await signInAs($, Persona.superAdmin);
    await refreshHome($);

    await pushRoute($, '/send-feedback');
    await $(TextField).enterText(feedback);
    await $('Send').tap();
    await $('Received. Thank you.').waitUntilVisible(timeout: slow);
    await back();
    await expectMine('Received');
    await back();

    await pushRoute($, '/admin/feedback');
    await $(inCard('Start work')).scrollTo();
    await $(inCard('Start work')).tap();
    await $(inCard('In progress')).waitUntilVisible(timeout: slow);
    await $(inCard('Back to received')).waitUntilVisible(timeout: slow);
    await back();
    await expectMine('In progress');
    await back();

    await pushRoute($, '/admin/feedback');
    await $(inCard('Mark handled')).scrollTo();
    await $(inCard('Mark handled')).tap();
    await $('Tell the sender').waitUntilVisible();
    await $(const ValueKey('handle-note')).enterText(_note);
    await $(AlertDialog).$(FilledButton).tap();
    await $(
      'Marked handled. The sender has been told.',
    ).waitUntilVisible(timeout: slow);
    await back();
    await expectMine('Closed');
    await $(inCard('TSR: $_note')).waitUntilVisible(timeout: slow);
  });
}
