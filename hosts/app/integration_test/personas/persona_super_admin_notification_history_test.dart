import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/screens/notification_history_screen.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: the send history loads with a message the system sent and
/// one whose audience was stored in an unusual shape.
///
/// Fixture: db/synthetic/patrol-notification-history.sql.
const _systemMessage = 'Patrol system message';
const _oddAudience = 'Patrol odd audience';

void main() {
  patrolAppTest('the send history shows messages without a sender', ($) async {
    const slow = Duration(seconds: 30);

    await signInAs($, Persona.superAdmin);
    await refreshHome($);

    await pushRoute($, '/admin/notification-history');
    await $(_systemMessage).waitUntilVisible(timeout: slow);
    await $(_oddAudience).waitUntilVisible(timeout: slow);

    final card = find.ancestor(
      of: find.text(_systemMessage),
      matching: find.byType(NotificationHistoryCard),
    );
    expect(
      find.descendant(of: card, matching: find.text('No sender name')),
      findsOneWidget,
    );

    await $(_systemMessage).tap();
    await $('SENT BY').scrollTo(view: find.byType(ListView).last);
    final sheet = find.byType(DraggableScrollableSheet);
    await $(
      find.descendant(of: sheet, matching: find.text('No sender name')),
    ).waitUntilVisible(timeout: slow);
  });
}
