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
/// (906001) (db/synthetic/patrol-dec-21-pieces.sql); the journey adds 906002
/// so the list holds two. The roster copies name and token only. Run it on
/// freshly reset lane data: it writes to the lane's synthetic data.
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

    // Add 906002 by token, so the roster holds two students.
    await $(const Key('add-student')).tap();
    await $.pump(
      const Duration(milliseconds: 500),
    ); // a focused field blinks, so never settles
    await $('Add a student').waitUntilVisible();
    await $(AlertDialog).$(TextField).enterText('906002');
    await $.pump(
      const Duration(milliseconds: 500),
    ); // a focused field blinks, so never settles
    await $(AlertDialog).$('Add').tap();
    await $(
      'Token 906002',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    await $(const Key('copy-student-906001')).tap();
    await $('Copied 1 student').waitUntilVisible();
    await _waitUntilGone($, 'Copied 1 student');

    await $(const Key('copy-all-students')).tap();
    await $('Copied 2 students').waitUntilVisible();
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
