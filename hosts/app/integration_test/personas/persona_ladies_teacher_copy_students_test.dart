import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher opens a student from the class roster and sees
/// the year of birth (issue 410), then copies one student's details and the
/// whole list (issue 399).
///
/// The ladies teacher teaches RTM1, whose roster holds Patrol Roster Student
/// (906001) alone (db/synthetic/patrol-dec-21-pieces.sql), so the whole list is
/// one student. The roster copies name and token only. It writes nothing.
void main() {
  patrolAppTest('a teacher copies a student and then the whole list', (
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

    // 906001 is born 2015 (the fixture); the teacher reads it on the card.
    final age = DateTime.now().toUtc().year - 2015;
    await $('Patrol Roster Student').tap();
    await $(
      'Born 2015 (about $age)',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    await $(BackButton).tap();
    await $(
      'Token 906001',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    await $(const Key('copy-student-906001')).tap();
    await $('Copied 1 student').waitUntilVisible();
    await _waitUntilGone($, 'Copied 1 student');

    await $(const Key('copy-all-students')).tap();
    await $('Copied 1 student').waitUntilVisible();
  });
}

/// Pumps until [text] is no longer on screen, for at most 30 seconds.
Future<void> _waitUntilGone(PatrolIntegrationTester $, String text) async {
  final deadline = DateTime.now().add(const Duration(seconds: 30));
  while ($(text).exists && DateTime.now().isBefore(deadline)) {
    await $.pump(const Duration(milliseconds: 250));
  }
  expect($(text), findsNothing);
}
