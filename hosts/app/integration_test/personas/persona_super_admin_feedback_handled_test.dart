import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a member is told when their feedback is handled (#437).
///
/// The super admin sends feedback, marks it handled with a note and the version
/// it was released in, finds the message in their own inbox, whole, and then
/// the version in My feedback (one person plays both parts, so the journey
/// signs in once). The inbox is opened before the message exists, so
/// this also shows that opening it again loads what has just arrived.
///
/// It sends to the persona's own devices only, and only on a synthetic lane.
const _title = 'Your feedback to TSR';
const _note = 'We are adding it in the next version.';
const _version = '9.9.9';
const _released = 'Released in version $_version';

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
    await $(TextField).enterText(feedback);
    await $('Send').tap();
    await $('Received. Thank you.').waitUntilVisible(timeout: slow);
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
    await $(const ValueKey('handle-note')).enterText(_note);
    await $(const ValueKey('handle-version')).enterText(_version);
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
          (w.data ?? '').contains(_released) &&
          (w.data ?? '').contains(_note),
    );
    await $(whole).waitUntilVisible(timeout: slow);
    await back(); // the sheet
    await back(); // the inbox

    // The item just sent is the newest, so it is first in My feedback.
    await pushRoute($, '/my-feedback');
    await $(find.textContaining(feedback)).waitUntilVisible(timeout: slow);
    await $(_released).waitUntilVisible(timeout: slow);
  });
}
