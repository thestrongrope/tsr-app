import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey (648), TC-MCQT-R19-02: a member who may review MCQs (the
/// persona Finance, given the permission) opens the ones to check from Home,
/// corrects the Gujarati draft under its English and puts it in use; Home then
/// says nothing about it.
/// Data: db/synthetic/patrol-standard-mcqs.sql.
void main() {
  patrolAppTest('a reviewer corrects an MCQ and puts it in use', ($) async {
    await signInAs($, Persona.finance);
    const settle = Duration(seconds: 30);
    await refreshHome($);

    await $('1 standard MCQ to check').scrollTo().tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-review-9740001-gu')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $('Patrol English question?').first.scrollTo();

    await $(const Key('mcq-edit-gu')).scrollTo().tap();
    await $.pumpAndSettle(timeout: settle);
    await $(
      const Key('mcq-q0-question'),
    ).scrollTo().enterText('Patrol Gujarati corrected?');
    await $(const Key('mcq-save')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $('Patrol Gujarati corrected?').first.scrollTo();

    await $(const Key('mcq-approve-gu')).scrollTo().tap();
    await $.pumpAndSettle(timeout: settle);
    await $('Gujarati · In use').first.scrollTo();

    await _back($);
    await $('No MCQ is waiting for you.').waitUntilVisible();
    await _back($);
    if ($('1 standard MCQ to check').exists) {
      throw StateError('Home still counts the MCQ that is now in use');
    }
  });
}

Future<void> _back(PatrolIntegrationTester $) async {
  await $(BackButton).first.tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
}
