import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/competition_screen.dart';

/// Persona journey: a signed-in member without `quiz:admin` (the gents admin,
/// who has a Manage tab) sees no Quiz admin, and its address leads nowhere
/// (#199).
void main() {
  patrolAppTest('without quiz:admin there is no Quiz admin', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await settle($);

    await still($, admin.reportsCard);
    expect(admin.quizAdminCard, findsNothing);

    await pushRoute($, '/admin/quiz');
    expect(admin.quizAdminTitle, findsNothing);
  });
}
