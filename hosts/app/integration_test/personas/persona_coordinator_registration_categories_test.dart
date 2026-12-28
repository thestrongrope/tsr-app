import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a gents coordinator follows up the newly registered and the
/// removed (issue 391). The invented people are those of
/// scripts/persona-cohort.sql; "Persona Reg Gents Removed" was removed from the
/// closed class AYP8. It writes nothing. It needs "Persona Reg Gents Place"
/// still waiting, so it runs before the journey that places them (file order).
void main() {
  patrolAppTest('coordinator sees who is newly registered and who was removed', (
    $,
  ) async {
    await signInAs($, Persona.coordinator);
    await refreshHome($);
    await openPersonaRegistrations($, report: true);

    await $('Persona Reg Gents Place').waitUntilVisible();
    expect(
      $('Place'),
      findsNothing,
      reason: 'placing is on the Manage page, the report only lists',
    );

    await _show($, 'Removed from a class');
    await $('Persona Reg Gents Removed').waitUntilVisible();
    expect($(RegExp('^Left AYP8 ')), findsOneWidget);
    expect($('Reason: Class deactivated: persona fixture'), findsOneWidget);
    expect(
      $('Persona Reg Ladies Removed'),
      findsNothing,
      reason: 'a gents coordinator must never see a ladies student',
    );

    await _show($, 'Newly registered');
    await $('Persona Reg Gents Place').waitUntilVisible();
    expect($('Persona Reg Gents Removed'), findsNothing);
    expect($('Persona Reg Ladies Place'), findsNothing);
  });
}

Future<void> _show(PatrolIntegrationTester $, String category) async {
  await $(const Key('registration-category')).tap();
  await $.pumpAndSettle();
  await $(category).last.tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
}
