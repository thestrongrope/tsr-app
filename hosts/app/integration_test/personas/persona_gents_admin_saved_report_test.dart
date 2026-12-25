import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/saved_report_screen.dart';

/// Persona journey (452): the gents admin opens the saved MCQ Adherence report
/// from Reports, narrows it to a level, opens a figure of one class and goes
/// back.
///
/// Uses the class RRW1 (gents, AMMAR) of db/synthetic/patrol-report-rows.sql,
/// which needs standard MCQs at its level.
void main() {
  patrolAppTest('a gents admin opens a figure of the saved MCQ report', (
    $,
  ) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    final report = SavedReportScreenObject($);
    const level = 'AMMAR';
    const code = 'RRW1';

    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.reportsCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await report.card.scrollTo();
    await report.card.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.title.waitUntilVisible();

    await report.levelChip(level).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.inForce(level).waitUntilVisible();

    await report.expectedFigure(code).scrollTo();
    await report.expectedFigure(code).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await report.classTitle(code).waitUntilVisible();
    await report.expectedRowsHeading.waitUntilVisible();
    expect(report.rowName, findsWidgets);

    await popRoute($);
    await report.title.waitUntilVisible();
    expect(report.inForce(level), findsOneWidget);
  });
}
