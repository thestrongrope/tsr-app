import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a reviewer records a WhatsApp request (#460,
/// TC-FEEDBACK-E2E-01).
///
/// The super admin records it for themselves (one person plays both parts, so
/// the journey signs in once), then reads it in the review list, in My feedback
/// and in the inbox.
///
/// It sends to the persona's own devices only, and only on a synthetic lane.
void main() {
  patrolAppTest('a recorded request reaches the member who asked', ($) async {
    const slow = Duration(seconds: 30);
    final request =
        'Patrol: please add a calendar. '
        '${DateTime.now().millisecondsSinceEpoch}';

    Future<void> back() async {
      await $.tester.binding.handlePopRoute();
      await $.pumpAndSettle(timeout: slow);
    }

    // The newest item is first in both lists; its card is keyed by its id.
    Finder inCard(Pattern text) => find.descendant(
      of: find.ancestor(
        of: find.textContaining(request),
        matching: find.byWidgetPredicate((w) => w.key is ValueKey<int>),
      ),
      matching: find.textContaining(text),
    );

    await signInAs($, Persona.superAdmin);
    await refreshHome($);

    await pushRoute($, '/admin/feedback');
    await $('Record a request').tap();
    await $(const Key('memberSearch')).enterText('Persona Super Admin');
    await $(Icons.search).tap();
    await $(
      ListTile,
    ).containing(find.textContaining('Persona Super Admin (')).tap();
    await $('Change').waitUntilVisible(timeout: slow);
    await $(const Key('requestText')).enterText(request);
    final button = await $(const Key('recordButton')).scrollTo();
    await button.tap();

    await $(
      'Recorded. The member has been told.',
    ).waitUntilVisible(timeout: slow);
    await $(
      inCard('From WhatsApp, recorded by Persona Super Admin'),
    ).waitUntilVisible(timeout: slow);
    await back();

    await pushRoute($, '/my-feedback');
    await $(inCard('Received')).waitUntilVisible(timeout: slow);
    await back();

    await pushRoute($, '/notifications');
    await $(find.textContaining(request)).waitUntilVisible(timeout: slow);
  });
}
