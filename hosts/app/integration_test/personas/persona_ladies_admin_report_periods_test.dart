import 'package:flutter/material.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: the ladies admin asks Student performance for everything
/// since 2022, and it shows a student of AYP1. It writes nothing.
void main() {
  patrolAppTest(
    'a period of years lists its students',
    ($) async {
      const load = Duration(seconds: 30);
      await signInAs($, Persona.ladiesAdmin);
      final admin = AdminSurfaceScreenObject($);

      await refreshHome($);
      await admin.manageTab.waitUntilVisible();
      await admin.manageTab.tap();
      await $.pumpAndSettle(timeout: load);
      await admin.reportsCard.waitUntilExists(timeout: load);
      await admin.reportsCard.scrollTo();
      await admin.reportsCard.tap();
      await $.pumpAndSettle(timeout: load);

      await admin.studentPerformanceCard.scrollTo();
      await admin.studentPerformanceCard.scrollTo();
      await admin.studentPerformanceCard.tap();
      await admin.studentPerformanceTitle.waitUntilVisible(timeout: load);
      await $(Icons.date_range).tap();
      await $.pumpAndSettle(timeout: load);
      // The range picker's pencil turns the calendar into two text fields.
      await $(Icons.edit_outlined).tap();
      await $.pumpAndSettle(timeout: load);
      await $(DateRangePickerDialog).$(TextField).at(0).enterText('01/01/2022');
      await $('OK').tap();
      await $.pumpAndSettle(timeout: load);
      await $('Persona Teach Ladies').waitUntilVisible(timeout: load);
    },
  );
}
