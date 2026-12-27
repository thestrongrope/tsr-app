import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/global_search_screen.dart';
import '../screens/weekly_check_screen.dart';

/// Persona journey (458): the gents admin opens two reports of the weekly
/// check. Pending work is narrowed to a city; in both, the rows behind a
/// class's figure are as many as the figure says. Then search finds one of them.
///
/// Reads one class, RRW1 (db/synthetic/patrol-report-rows.sql): class dates
/// with no form, and forms filled only when the fixture was loaded, so those
/// of the past weeks are late. It writes nothing.
void main() {
  patrolAppTest('a gents admin does the weekly check', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    final check = WeeklyCheckScreenObject($);
    const city = 'Mumbai';

    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.reportsCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await check.formsLateCard.scrollTo();
    await check.formsLateCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await check.title('Forms filled late').waitUntilVisible();
    await _openFigure($, check, 'Filled late');

    await popRoute($);
    await popRoute($);
    await check.pendingWorkCard.scrollTo();
    await check.pendingWorkCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await check.title('Pending work').waitUntilVisible();

    await check.cityFilter.scrollTo();
    await check.cityFilter.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await check.choice(city).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await check.inForce(city).waitUntilExists();
    await _openFigure($, check, 'Forms not filled');

    // Search knows the reports the server names (504).
    await pushRoute($, '/search');
    final search = GlobalSearchScreenObject($);
    await search.field.enterText('late forms');
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $('Forms filled late').waitUntilVisible();
    await $('Forms filled late').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await check.title('Forms filled late').waitUntilVisible();
  });
}

/// Finds the fixture's class, opens its [label] figure and counts the rows.
Future<void> _openFigure(
  PatrolIntegrationTester $,
  WeeklyCheckScreenObject check,
  String label,
) async {
  const code = 'RRW1';
  await check.search.scrollTo();
  await check.search.enterText(code);
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));

  final figure = check.figure(code, label);
  await figure.scrollTo();
  final count = int.parse(figure.text!.split(': ').last);
  expect(count, greaterThan(0));
  await figure.tap();
  await $.pumpAndSettle(timeout: const Duration(seconds: 30));

  await check.title(code).waitUntilVisible();
  await $(label).waitUntilVisible();
  expect(check.rowCards, findsNWidgets(count));
}
