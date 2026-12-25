import 'package:flutter/material.dart';
import 'package:the_strong_rope/features/reports/widgets/month_range.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: the period chosen on a report is the period shown.
///
/// The ladies admin opens the weekly report and picks a From month two months
/// back: it shows that month's first week. AYP1's sessions of the last days
/// (db/synthetic/patrol-matrix-sessions.sql) keep the report from being empty.
/// Then Student performance is asked for everything since 2022, and shows a
/// student of AYP1. It writes nothing.
void main() {
  patrolAppTest(
    'a chosen month is shown, and a period of years lists its students',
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

      await admin.weeklyReportCard.scrollTo();
      await admin.weeklyReportCard.scrollTo();
      await admin.weeklyReportCard.tap();
      await admin.weeklyReportTitle.waitUntilVisible(timeout: load);
      final months = lastMonths(12);
      await $(ValueKey('From-${months.first}')).tap();
      await $.pumpAndSettle(timeout: load);
      await $(monthLabel(months[2])).last.tap();
      await $.pumpAndSettle(timeout: load);
      final chosen = monthLabel(months[2]).replaceFirst(' ', '-');
      await $('$chosen · Wk 1').waitUntilVisible(timeout: load);

      await popRoute($);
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
