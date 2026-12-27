import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher of a Miqdad class adds a student by token number
/// and removes another from the class roster (teachers add and remove students).
///
/// The ladies teacher is a plain member (no role) who teaches RTM1, a Miqdad
/// class, and RTS1, a Salman class (db/synthetic/patrol-dec-21-pieces.sql).
/// RTM1's roster holds Patrol Roster Student (906001); 906002 is a free member.
/// The roster screen offers the add button and a remove button per row; the
/// Salman class's roster offers neither. Writes only to the lane's synthetic data.
void main() {
  patrolAppTest('a Miqdad teacher adds a student by token and removes one', (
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
      'Patrol Roster Student',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    await $('Token 906001').waitUntilVisible();

    // Add 906002 by token.
    await $(const Key('add-student')).waitUntilVisible();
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
    // The tap settles until the snackbar has gone, so the row is the proof.
    await $(
      'Patrol Free Student',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    // Remove 906001, with a reason.
    await $(const Key('remove-student-906001')).tap();
    await $.pump(
      const Duration(milliseconds: 500),
    ); // a focused field blinks, so never settles
    await $('Remove Patrol Roster Student?').waitUntilVisible();
    await $(AlertDialog).$(TextField).enterText('Patrol journey');
    await $.pump(
      const Duration(milliseconds: 500),
    ); // a focused field blinks, so never settles
    await $(AlertDialog).$('Remove').tap();
    await _waitUntilGone($, 'Token 906001');
    expect($('Token 906002'), findsOneWidget);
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
