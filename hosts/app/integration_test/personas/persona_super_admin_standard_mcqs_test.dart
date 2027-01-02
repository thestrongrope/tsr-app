import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey (648): the super admin on the Standard MCQs page.
///
/// TC-MCQT-R10-01: a lesson in its three languages, the right answer marked,
/// side by side on a wide window and one at a time under the English on a
/// narrow one. TC-MCQT-R9-01: a lesson is added, put in use, changed, put in
/// use again, and then offered to a class of its level. TC-MCQT-R24-01: a
/// paste preview names the new level and the number of questions now and after.
/// TC-MCQT-R22-01: the new lesson is taken out of use and the class is no longer
/// offered it. TC-MCQT-R17-01: the lesson is chosen and its Roman Urdu
/// assigned to a reviewer, who is then named in the list.
/// Data: db/synthetic/patrol-standard-mcqs.sql.
void main() {
  patrolAppTest('super admin writes a standard MCQ and a class is offered it', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    final admin = AdminSurfaceScreenObject($);
    const settle = Duration(seconds: 30);
    await refreshHome($);

    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: settle);
    // A long, lazily built list: scroll to the card before tapping.
    await admin.standardMcqsCard.scrollTo();
    await admin.standardMcqsCard.tap();
    await $.pumpAndSettle(timeout: settle);
    await admin.standardMcqsTitle.waitUntilVisible();

    // The three languages of the seeded lesson.
    await _search($, 'ZZ-PAGE-01');
    await $(const Key('mcq-set-9740001')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $('Patrol English question?').scrollTo();
    await $('Patrol Urdu sawal?').scrollTo();
    await $('Right answer').first.waitUntilVisible();
    final narrow = find
        .byKey(const Key('mcq-language-gu'))
        .evaluate()
        .isNotEmpty;
    if (narrow) {
      await $(const Key('mcq-language-gu')).tap();
      await $.pumpAndSettle(timeout: settle);
    } else {
      expect(
        $.tester.getTopLeft(find.text('Patrol Urdu sawal?')).dy,
        $.tester.getTopLeft(find.text('Patrol English question?')).dy,
        reason: 'the languages stand side by side',
      );
    }
    await $('Patrol Gujarati prashn?').scrollTo();
    if (narrow) await _back($);

    // Assigned to a reviewer to check.
    await $(const Key('mcq-select')).tap();
    await $(const Key('mcq-set-9740001')).tap();
    await $(const Key('mcq-assign')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-assign-language')).tap();
    await $('Roman Urdu').last.tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-assign-reviewer')).tap();
    await $('Persona Finance').last.tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-assign-confirm')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $(find.textContaining('with Persona Finance')).first.scrollTo();

    // A new lesson.
    await $(const Key('mcq-new')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-code')).enterText('ZZ-PAGE-NEW');
    await $(const Key('mcq-level-4')).tap();
    await $(const Key('mcq-topic')).scrollTo().enterText('Aqaed');
    await $(const Key('mcq-subject')).scrollTo().enterText('Patrol page book');
    await $(
      const Key('mcq-lesson'),
    ).scrollTo().enterText('Patrol added lesson');
    await $(const Key('mcq-name')).scrollTo().enterText('Added');
    await $(const Key('mcq-add-question')).scrollTo().tap();
    await $(
      const Key('mcq-q0-question'),
    ).scrollTo().enterText('Patrol added question?');
    await $(const Key('mcq-q0-answer')).scrollTo().enterText('Yes');
    await $(const Key('mcq-q0-option1')).scrollTo().enterText('No');
    await $(const Key('mcq-save')).tap();
    await $.pumpAndSettle(timeout: settle);

    // Put in use, changed, put in use again.
    await _search($, 'ZZ-PAGE-NEW');
    await $('ZZ-PAGE-NEW · Added').tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-approve-en')).scrollTo().tap();
    await $.pumpAndSettle(timeout: settle);
    await $('English · In use').waitUntilVisible();
    await $(const Key('mcq-edit-en')).scrollTo().tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-name')).scrollTo().enterText('Changed');
    await $(const Key('mcq-save')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-approve-en')).scrollTo().tap();
    await $.pumpAndSettle(timeout: settle);
    await $('English · In use').waitUntilVisible();

    if (narrow) await _back($);
    await _previewPaste($);

    // A class of the level is offered it.
    await pushRoute($, '/classes/9740001/mcq/manage/standard');
    await $('Patrol added lesson - Changed').scrollTo();
    await _back($);

    // Taken out of use, it is offered no more.
    await _search($, 'ZZ-PAGE-NEW');
    await $('ZZ-PAGE-NEW · Changed').tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const Key('mcq-withdraw-en')).scrollTo().tap();
    await $(const Key('mcq-withdraw-confirm')).tap();
    await $.pumpAndSettle(timeout: settle);
    await $('English · Draft').waitUntilVisible();
    await pushRoute($, '/classes/9740001/mcq/manage/standard');
    // The seeded lesson shows that the list is there; the withdrawn one is not.
    await $('Patrol page lesson - One').scrollTo();
    expect($('Patrol added lesson - Changed'), findsNothing);
  });
}

/// Previews two rows for the seeded lesson, of one question and for Ammar, at
/// the level Miqdad; saves nothing. Starts and ends on the list.
Future<void> _previewPaste(PatrolIntegrationTester $) async {
  const settle = Duration(seconds: 30);
  const row = 'EN-ZZ-PAGE-01\tAqaed\tPatrol page book\tPatrol page lesson\tOne';
  await $(const Key('mcq-paste')).tap();
  await $.pumpAndSettle(timeout: settle);
  await $(const Key('mcq-paste-level')).tap();
  await $('Miqdad').last.tap();
  await $.pumpAndSettle(timeout: settle);
  await $(
    const Key('mcq-paste-text'),
  ).enterText('$row\tPasted one?\tYes\n$row\tPasted two?\tNo');
  await $(const Key('mcq-paste-preview')).scrollTo().tap();
  await $.pumpAndSettle(timeout: settle);
  await $(find.textContaining('1 question now, 2 after')).scrollTo();
  await $(
    find.textContaining('Will also be offered to Miqdad'),
  ).waitUntilVisible();
  await _back($);
}

/// Types into the page's search box and waits for the server's answer.
Future<void> _search(PatrolIntegrationTester $, String text) async {
  await $(const Key('mcq-search')).enterText(text);
  await $.pump(const Duration(seconds: 1));
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
}

Future<void> _back(PatrolIntegrationTester $) async {
  await $(BackButton).tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
}
