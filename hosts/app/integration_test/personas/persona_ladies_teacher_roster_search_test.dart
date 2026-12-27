import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher of a Miqdad class searches the class roster by
/// name and by token, and sees no add or remove button (the teacher's right to
/// change students is switched off).
///
/// The ladies teacher is a plain member (no role) who teaches RTM1, a Miqdad
/// class. Its roster holds Patrol Roster Student (906001)
/// (db/synthetic/patrol-dec-21-pieces.sql). It writes nothing.
void main() {
  patrolAppTest('a Miqdad teacher searches the roster and cannot change it', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);
    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'RTM1');

    await $('Class Students').scrollTo();
    await $('Class Students').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(
      'Token 906001',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    expect($(const Key('add-student')), findsNothing);
    expect($(const Key('remove-student-906001')), findsNothing);

    await $(TextField).enterText('zzzz');
    await $('No student matches your search.').waitUntilVisible();
    expect($('Token 906001'), findsNothing);

    await $(TextField).enterText('roster stu');
    await $('Token 906001').waitUntilVisible();

    await $(TextField).enterText('906001');
    await $('Patrol Roster Student').waitUntilVisible();
  });
}
