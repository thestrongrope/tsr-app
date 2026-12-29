import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/persona_session.dart';
import 'admin_surface_screen.dart';

/// Steps on the screens that prepare a quiz of our own (#199).

Future<void> openQuizAdmin(PatrolIntegrationTester $) async {
  final admin = AdminSurfaceScreenObject($);
  await refreshHome($);
  await admin.manageTab.waitUntilVisible();
  await admin.manageTab.tap();
  await settle($);
  await admin.quizAdminCard.scrollTo();
  await admin.quizAdminCard.tap();
  await settle($);
}

Future<void> settle(PatrolIntegrationTester $) =>
    $.pumpAndSettle(timeout: const Duration(seconds: 30));

/// Scrolls either way until the widget is on screen.
Future<void> show(PatrolIntegrationTester $, Finder finder) async {
  await $(finder).waitUntilExists(timeout: const Duration(seconds: 30));
  await $.tester.ensureVisible(finder);
  await settle($);
}

Future<void> tapKey(PatrolIntegrationTester $, String key) async {
  await show($, find.byKey(Key(key)));
  await $(Key(key)).tap();
  await settle($);
}

Future<void> typeInto(
  PatrolIntegrationTester $,
  String key,
  String text,
) async {
  await show($, find.byKey(Key(key)));
  await $(Key(key)).enterText(text);
  await settle($);
}

/// What is typed in the field.
String fieldText(PatrolIntegrationTester $, String key) => $.tester
    .widget<EditableText>(
      find.descendant(
        of: find.byKey(Key(key)),
        matching: find.byType(EditableText),
      ),
    )
    .controller
    .text;

Future<void> goBack(PatrolIntegrationTester $) async {
  await $(BackButton).tap();
  await settle($);
}

/// Brings [finder] on screen, without the keyboard, and stays there long enough
/// for a recording of the run to hold a still picture of it.
Future<void> still(PatrolIntegrationTester $, Finder finder) async {
  FocusManager.instance.primaryFocus?.unfocus();
  await settle($);
  await show($, finder);
  await Future<void>.delayed(const Duration(seconds: 3));
}

Future<void> addPrize(PatrolIntegrationTester $) async {
  await tapKey($, 'competition-add-prize');
  await typeInto($, 'competition-prize-label-0', 'First');
  await typeInto($, 'competition-prize-winners-0', '2');
}

/// A new question with two options, the second marked correct unless [mark]
/// is false.
Future<void> typeQuestion(PatrolIntegrationTester $, {bool mark = true}) async {
  await tapKey($, 'question-add');
  await typeInto($, 'question-0-text', 'Which one is correct?');
  await typeInto($, 'question-0-option-0', 'This one');
  await typeInto($, 'question-0-option-1', 'That one');
  if (mark) await tapKey($, 'question-0-correct-1');
}
