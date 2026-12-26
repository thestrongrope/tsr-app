import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/weekly_check_screen.dart';

/// Persona journey (458): the gents admin reads the message for a class's late
/// forms and leaves without opening it.
///
/// Reads one class, RRW1 (db/synthetic/patrol-report-rows.sql), whose teacher
/// has a number and whose past forms count as late. It never confirms, so
/// WhatsApp does not open and nothing is recorded.
void main() {
  patrolAppTest('a gents admin reads a message to a teacher', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    final check = WeeklyCheckScreenObject($);
    const code = 'RRW1';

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

    await check.search.scrollTo();
    await check.search.enterText(code);
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await check.messageButton(code).scrollTo();
    await check.messageButton(code).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await check.messageHeading.waitUntilVisible();
    await check.messageText(code).waitUntilVisible();
    await check.openWhatsApp.waitUntilVisible();
    await check.cancel.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    expect(check.messageHeading, findsNothing);
  });
}
