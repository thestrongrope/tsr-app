import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a coordinator who also teaches sees their own students from
/// the class page (MATRIX-R36, MATRIX-R41) and opens one student's sessions
/// from their name (FIG-R21) and from their card (FIG-R20).
///
/// The persona teaches CTC1, whose one student is Patrol Own Student, and is
/// assigned CTC2, which holds Patrol Other Student
/// (db/synthetic/patrol-teach-coordinator.sql). The own student attended 2 of
/// the 3 sessions of CTC1. It writes nothing.
void main() {
  patrolAppTest('a teaching coordinator opens their own student\'s sessions', (
    $,
  ) async {
    await signInAs($, Persona.teachingCoordinator);

    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'CTC1');

    await $("My students' progress").scrollTo();
    await $("My students' progress").tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(AppBar).$("My students' progress").waitUntilVisible();
    await $(
      'Patrol Own Student',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    expect($('Patrol Other Student'), findsNothing);

    await $('Patrol Own Student').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await _expectSessions($);

    await pushRoute($, '/students/905302');
    await $(
      'Sessions and MCQs',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    await $('Sessions and MCQs').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await _expectSessions($);
  });
}

/// The rows page of the own student: 2 present of 3.
Future<void> _expectSessions(PatrolIntegrationTester $) async {
  await $('Present 2').waitUntilVisible(timeout: const Duration(seconds: 30));
  expect($('All 3'), findsOneWidget);
  expect($('Present'), findsNWidgets(2));
}
