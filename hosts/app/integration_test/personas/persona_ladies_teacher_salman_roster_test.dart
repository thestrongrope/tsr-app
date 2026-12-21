import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher of a Salman class sees the roster but neither the
/// add button nor a remove button (teachers add and remove students).
///
/// The ladies teacher teaches RTS1, a Salman class whose one student is Patrol
/// Salman Student (906003; db/synthetic/patrol-dec-21-pieces.sql). The roster
/// shows the row first, so the absences are read from a rendered screen. It
/// writes nothing.
void main() {
  patrolAppTest('a Salman teacher sees no add or remove student button', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);
    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'RTS1');

    await $('Class Students').scrollTo();
    await $('Class Students').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(
      'Patrol Salman Student',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    await $('Token 906003').waitUntilVisible();

    expect($(const Key('add-student')), findsNothing);
    expect($(const Key('remove-student-906003')), findsNothing);
  });
}
