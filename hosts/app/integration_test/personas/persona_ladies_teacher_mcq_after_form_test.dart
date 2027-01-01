import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/conduction_screen.dart';

/// Persona journey (513): a teacher saves a class form, takes the offer to add
/// an MCQ, and reaches the editor of the one just added.
///
/// The form ticks "Other", so the Urdu MCQ, last in the list by its code
/// (db/synthetic/patrol-mcq-after-form.sql), must stand first: it is on screen
/// without scrolling. Writes one form and one draft quiz, gone at the next
/// reset; nothing is published.
void main() {
  patrolAppTest('a teacher adds an MCQ right after the class form', ($) async {
    await signInAs($, Persona.ladiesTeacher);
    final conduction = ConductionScreenObject($);
    const settle = Duration(seconds: 30);

    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'AYP1');
    await $('Class Conduction').scrollTo();
    await $('Class Conduction').tap();
    await $.pumpAndSettle(timeout: settle);
    await conduction.addRecordButton.waitUntilVisible();
    await conduction.addRecordButton.tap();
    await $.pumpAndSettle(timeout: settle);
    await conduction.addFormTitle.waitUntilVisible();

    await conduction.durationHour(1).scrollTo();
    await conduction.durationHour(1).tap();
    await conduction.durationTotal(60).waitUntilExists();

    await $('Other').scrollTo();
    await $('Other').tap();
    await $.pumpAndSettle(timeout: settle);
    final topic = $(TextFormField).containing('Topic covered (required)...');
    await topic.scrollTo();
    await topic.enterText('Patrol Urdu lesson');
    await $.pumpAndSettle(timeout: settle);
    if ($(find.text('Select All', skipOffstage: false)).exists) {
      await $('Select All').scrollTo();
      await $('Select All').tap();
      await $.pumpAndSettle(timeout: settle);
    }

    await conduction.saveButton.tap();
    await $('Add an MCQ for this class?').waitUntilVisible();
    await $('Choose an MCQ').tap();
    await $.pumpAndSettle(timeout: settle);

    await $('Patrol Urdu - One').waitUntilVisible();
    await $('Copy').first.tap();
    await $(AppBar).$('Edit Quiz').waitUntilVisible();
    await $(find.textContaining('Patrol Urdu')).first.waitUntilVisible();
  });
}
