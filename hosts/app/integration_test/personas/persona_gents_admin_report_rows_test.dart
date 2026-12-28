import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: a gents admin opens the rows behind a class's figure
/// (FIG-R10) of the Conduction report.
///
/// Reads one class, RRW1 (db/synthetic/patrol-report-rows.sql). The figure is
/// read from the screen, and the sheet behind it must count the same. It writes
/// nothing.
void main() {
  patrolAppTest('a gents admin opens the rows behind a class figure', ($) async {
    await signInAs($, Persona.gentsAdmin);
    await refreshHome($);

    final admin = AdminSurfaceScreenObject($);
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.reportsCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.conductionReportCard.scrollTo();
    await admin.conductionReportCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await _showOnlyTheClass($);

    // The overall figure: the week's card has no count beside "Conducted".
    final overall = $(RegExp(r'^Conducted \d+$')).text!;
    final weeks = int.parse(overall.split(' ').last);
    await _open($, overall);

    final sheet = $(const ValueKey('conduction-rows-sheet'));
    await sheet.waitUntilVisible(timeout: const Duration(seconds: 30));
    expect(
      sheet.$(RegExp(r'^Overall, \d{4}-\d{2}-\d{2} to \d{4}-\d{2}-\d{2}$')),
      findsOneWidget,
    );
    // The card under the sheet still shows the figure; only the chip is one.
    expect(_chip($, overall).selected, isTrue);
    expect(sheet.$(ListTile), findsNWidgets(weeks));
  });
}

/// Narrows a report to the fixture's class, so every figure on screen is its.
Future<void> _showOnlyTheClass(PatrolIntegrationTester $) async {
  await $(
    TextField,
  ).waitUntilVisible(timeout: const Duration(seconds: 30)).enterText('RRW1');
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  await $(
    RegExp('^RRW1 · '),
  ).first.waitUntilVisible(timeout: const Duration(seconds: 30));
}

/// Scrolls to the figure or chip reading [text] and taps it.
Future<void> _open(PatrolIntegrationTester $, String text) async {
  await $.tester.ensureVisible($(text).finder);
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  await $(text).tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
}

ChoiceChip _chip(PatrolIntegrationTester $, String label) =>
    $.tester.widget<ChoiceChip>(
      find.ancestor(of: $(label).finder, matching: find.byType(ChoiceChip)),
    );
