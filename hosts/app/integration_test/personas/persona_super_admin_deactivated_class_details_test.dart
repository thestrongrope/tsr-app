import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: the super admin taps a class of the Deactivated classes
/// list and its read-only details open (#382).
///
/// RDC1 is deactivated by the fixture (db/synthetic/patrol-dec-21-pieces.sql).
/// Its row key is `deactivated-class-<id>`; the id is not fixed, so the row is
/// found by its text and its key's prefix. The details screen is titled
/// "Deactivated class" and shows the class's name and code. It writes nothing.
void main() {
  patrolAppTest('super admin opens a deactivated class from the list', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    final admin = AdminSurfaceScreenObject($);
    await refreshHome($);

    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.deactivatedClassesCard.scrollTo();
    await admin.deactivatedClassesCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(RegExp(r'^\d+ deactivated$')).waitUntilVisible();

    final row = find.byWidgetPredicate(
      (w) =>
          w.key is ValueKey<String> &&
          (w.key! as ValueKey<String>).value.startsWith('deactivated-class-'),
    );
    await $(row).waitUntilVisible(timeout: const Duration(seconds: 30));
    await $(row).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(AppBar)
        .$('Deactivated class')
        .waitUntilVisible(timeout: const Duration(seconds: 30));
    await $('PIECES DEACTIVATED DEMO').waitUntilVisible();
    await $('RDC1').waitUntilVisible();
  });
}
