import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/weekly_check_screen.dart';

/// Persona journey (504): the gents admin opens the saved Class summary and
/// Conduction from Reports. In both, the rows behind a class's Held figure are
/// as many as the figure says, and both shares are named.
///
/// Reads one class, RRW1 (db/synthetic/patrol-report-rows.sql). It writes
/// nothing.
void main() {
  patrolAppTest('a gents admin opens Class summary and Conduction', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);

    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.reportsCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await _openHeld($, card: 'Class summary (new)', title: 'Class summary');
    await popRoute($);
    await popRoute($);
    await _openHeld($, card: 'Conduction (new)', title: 'Conduction');
  });
}

/// Opens the report, finds the fixture's class, opens its Held figure and
/// counts the rows.
Future<void> _openHeld(
  PatrolIntegrationTester $, {
  required String card,
  required String title,
}) async {
  const code = 'RRW1';
  final report = WeeklyCheckScreenObject($);
  await $(card).scrollTo();
  await $(card).tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  await report.title(title).waitUntilVisible();

  await report.search.scrollTo();
  await report.search.enterText(code);
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  await report.share(code, 'Held, of expected').scrollTo();
  await report.share(code, 'Held, of forms filled').scrollTo();

  final figure = report.figure(code, 'Held');
  await figure.scrollTo();
  final count = int.parse(figure.text!.split(': ').last);
  expect(count, greaterThan(0));
  await figure.tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));

  await report.title(code).waitUntilVisible();
  await $('Held').waitUntilVisible();
  expect(report.rowCards, findsNWidgets(count));
}
