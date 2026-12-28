import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: the super admin opens Classes with missing details from the
/// Manage tab, searches for the class the fixture leaves without a start date and
/// city, and taps it to reach the class's manage screen (issue 389, GAPS-R7).
///
/// MDC1 comes from db/synthetic/patrol-missing-details.sql. Its row key is
/// `missing-details-class-<id>`; the id is not fixed, so the row is found by its
/// key's prefix. The journey writes nothing.
void main() {
  patrolAppTest(
    'super admin lists a class with a missing detail and opens it',
    ($) async {
      await signInAs($, Persona.superAdmin);
      final admin = AdminSurfaceScreenObject($);
      await refreshHome($);

      await admin.manageTab.waitUntilVisible();
      await admin.manageTab.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      final card = $(const ValueKey<String>('classes-missing-details'));
      await card.scrollTo();
      await card.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));

      await $(AppBar)
          .$('Classes with missing details')
          .waitUntilVisible(timeout: const Duration(seconds: 30));

      // A search that matches nothing says so; then the class is found by its
      // code. Lower case, so the typed words are not the row's text.
      await $(TextField).enterText('zzzz');
      await $('No class matches your search.').waitUntilVisible();
      await $(TextField).enterText('mdc1');
      await $('MDC1').waitUntilVisible();
      expect($('PIECES MISSING DETAILS DEMO'), findsNothing);
      await $('No start date').waitUntilVisible();
      await $('No city').waitUntilVisible();

      final row = find.byWidgetPredicate(
        (w) =>
            w.key is ValueKey<String> &&
            (w.key! as ValueKey<String>).value.startsWith(
              'missing-details-class-',
            ),
      );
      await $(row).first.tap();
      // The search field may keep focus, and a blinking cursor never settles.
      await $(
        AppBar,
      ).$('MDC1').waitUntilVisible(timeout: const Duration(seconds: 30));
    },
  );
}
