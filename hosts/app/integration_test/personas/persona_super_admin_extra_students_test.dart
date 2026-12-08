import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/manage_class_screen.dart';

/// Persona journey: the super admin turns a class's legacy free-text extra
/// students into members, from the Students tab of Manage class (the web's
/// "Legacy Extra Students (Readonly)" panel).
///
/// Needs the class the persona lane seeds in `db/synthetic/patrol-extra-students.sql`:
/// code XST1, no students, and two names in its legacy text. The journey finds
/// it by that code on the class list. Writes only to that invented class, and
/// the lane rebuilds it before every journey.
void main() {
  patrolAppTest('super admin migrates the legacy extra students of a class', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    final manage = ManageClassScreenObject($);

    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'XST1');

    await manage.manageClassTile.waitUntilVisible();
    await manage.manageClassTile.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await manage.studentsTab.waitUntilVisible();
    await manage.studentsTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 10));

    // The panel shows the old text read-only, and nobody is enrolled yet.
    await manage.legacyPanelTitle.waitUntilVisible();
    expect($(RegExp('Extra One')), findsOneWidget);
    await manage.activeSegment.waitUntilVisible();
    expect(manage.countOf(manage.activeSegment), 0);

    // Migrate asks first; Cancel changes nothing, then confirm.
    await manage.migrateButton.tap();
    await manage.confirmMigrateButton.waitUntilVisible();
    await $('Cancel').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 10));
    expect(manage.legacyPanelTitle, findsOneWidget);

    await manage.migrateButton.tap();
    await manage.confirmMigrateButton.waitUntilVisible();
    await manage.confirmMigrateButton.tap();
    await manage.migratedMessage.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );

    // The text is gone and the two names are now enrolled members.
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    expect(manage.legacyPanelTitle, findsNothing);
    await manage.activeSegment.waitUntilVisible();
    expect(manage.countOf(manage.activeSegment), 2);
    await $('Extra One').waitUntilVisible();
    await $('Extra Two').waitUntilVisible();
  });
}
