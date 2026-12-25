import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a member is told when their feedback is handled (#437).
///
/// The super admin sends feedback, marks it handled with a note, and finds the
/// message in their own inbox, whole (one person plays both parts, so the
/// journey signs in once). The inbox is opened before the message exists, so
/// this also shows that opening it again loads what has just arrived.
///
/// It sends to the persona's own devices only, and only on a synthetic lane.
const _title = 'Your feedback to TSR';
const _note = 'We are adding it in the next version.';

void main() {
  patrolAppTest('a sender is told that their feedback is handled', ($) async {
    const slow = Duration(seconds: 30);
    final feedback =
        'Patrol: please add a calendar of the Islamic dates to the app, with '
        'the days of the month in full, so that we can plan our classes. '
        '${DateTime.now().millisecondsSinceEpoch}';

    Future<void> back() async {
      await $.tester.binding.handlePopRoute();
      await $.pumpAndSettle(timeout: slow);
    }

    await signInAs($, Persona.superAdmin);
    await refreshHome($);

    await pushRoute($, '/notifications');
    await $(AppBar).waitUntilVisible(timeout: slow);
    if ($(_title).exists) {
      throw StateError('the fixture already holds "$_title"');
    }
    await back();

    await pushRoute($, '/send-feedback');
    await $(const Key('feedback-text')).enterText(feedback);
    await $(const Key('feedback-send')).tap();
    await $(
      'Thank you. Your feedback was sent.',
    ).waitUntilVisible(timeout: slow);
    await back();

    // The newest unhandled item is first in the list.
    await pushRoute($, '/admin/feedback');
    final text = $(find.textContaining(feedback));
    await text.scrollTo();
    final card = find.ancestor(
      of: find.textContaining(feedback),
      matching: find.byWidgetPredicate((w) => w.key is ValueKey<int>),
    );
    final mark = $(
      find.descendant(of: card, matching: find.text('Mark handled')),
    );
    await mark.scrollTo();
    await mark.tap();
    await $('Tell the sender').waitUntilVisible();
    await $(AlertDialog).$(TextField).enterText(_note);
    await $(AlertDialog).$(FilledButton).tap();
    await $(
      'Marked handled. The sender has been told.',
    ).waitUntilVisible(timeout: slow);
    await back();

    await pushRoute($, '/notifications');
    await $(_title).waitUntilVisible(timeout: slow);
    await $(_title).tap();
    await $.pumpAndSettle(timeout: slow);

    // The sheet over the list holds the whole feedback and the whole note; the
    // row behind it cuts them.
    final whole = find.byWidgetPredicate(
      (w) =>
          w is Text &&
          w.maxLines == null &&
          (w.data ?? '').contains(feedback) &&
          (w.data ?? '').contains(_note),
    );
    await $(whole).waitUntilVisible(timeout: slow);
  });
}
