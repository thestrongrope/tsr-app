import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey (648), TC-MCQT-R9-01's other half: without the permission
/// the Standard MCQs page is not in Manage and its address does not open it.
/// The routes' own refusals are db/tests/McqPageTests.cs.
void main() {
  patrolAppTest('a gender admin has no Standard MCQs page', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    await refreshHome($);

    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.thisWeekRow.waitUntilVisible();
    expect(admin.standardMcqsCard, findsNothing);

    await pushRoute($, '/admin/standard-mcqs');
    expect(admin.standardMcqsTitle, findsNothing);
  });
}
