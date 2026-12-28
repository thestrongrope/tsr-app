import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/router/route_config.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/weekly_check_screen.dart';

/// Persona journey (504): the gents admin opens the saved Weekly report from
/// Reports, finds a class and steps back through its weeks.
///
/// Reads one class, RRW1 (db/synthetic/patrol-report-rows.sql): held in the
/// last completed week, no form in the one before. Then the old Weekly report's
/// address opens the same report (REP-R58). It writes nothing.
void main() {
  patrolAppTest('a gents admin steps through the saved Weekly report', (
    $,
  ) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    final report = WeeklyCheckScreenObject($);

    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.reportsCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $('Weekly report (new)').scrollTo();
    await $('Weekly report (new)').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.title('Weekly report').waitUntilVisible();

    await report.search.scrollTo();
    await report.search.enterText('RRW1');
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.weekResult('RRW1', 'Conducted').scrollTo();

    await report.previousWeek.scrollTo();
    await report.previousWeek.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.weekResult('RRW1', 'Not filled').scrollTo();
    expect(report.weekResult('RRW1', 'Conducted'), findsNothing);

    // TC-REP-R58-05: the old report's address opens the saved one, with rows.
    await popRoute($);
    await pushRoute($, AppRoutes.adminWeeklyReport);
    await report.title('Weekly report').waitUntilVisible();
    await report.search.scrollTo();
    await report.search.enterText('RRW1');
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.weekResult('RRW1', 'Conducted').scrollTo();
  });
}
