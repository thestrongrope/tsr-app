import 'package:flutter/material.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a member in a class opens "Student profile" from the Me tab
/// and saves it unchanged (the student profile, for a member already enrolled).
///
/// Persona Member is enrolled in AYD1. The Me tab offers "Student profile"; it
/// opens the form titled "Student profile" with a "Save changes" button, and
/// saving shows "Your student profile is up to date." The persona has stored no
/// profile, so the test fills the three required fields; it writes the member's
/// own invented row only.
void main() {
  patrolAppTest('an enrolled member opens and saves the student profile', (
    $,
  ) async {
    await signInAs($, Persona.member);
    await refreshHome($);
    await openTab($, 'Me');

    await $(const ValueKey('student-profile')).scrollTo();
    await $(const ValueKey('student-profile')).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(AppBar)
        .$('Student profile')
        .waitUntilVisible(timeout: const Duration(seconds: 30));
    // The persona has stored no profile, so the three required fields are empty.
    await $(TextFormField).at(0).enterText('Andheri');
    await $(TextFormField).at(1).enterText('2000');
    await $(TextFormField).at(2).enterText('2');
    await $.pumpAndSettle(timeout: const Duration(seconds: 10));
    await $('Save changes').scrollTo();
    await $('Save changes').tap();
    // No settle here: the saved dialog animates, so the app never goes idle.

    await $(
      'Your student profile is up to date.',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
  });
}
