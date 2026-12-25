import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey: a gents admin reads the dates behind a pending count
/// (PCF-R7, PCF-R1; TC-PCF-R7-02).
///
/// Reads one class, RRW1 (db/synthetic/patrol-report-rows.sql): it meets on
/// Wednesdays and its teacher has no other class. The Wednesday two weeks back
/// has no form, so at least one date is pending in the last 4 weeks on any day
/// the journey runs. The count and the dates are read from the screen, and the
/// reminder's preview must name the same. The reminder is cancelled, so the
/// journey writes nothing.
void main() {
  patrolAppTest('a gents admin reads the dates behind a pending count', (
    $,
  ) async {
    await signInAs($, Persona.gentsAdmin);
    await refreshHome($);

    final admin = AdminSurfaceScreenObject($);
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.reportsCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await admin.pendingReportCard.scrollTo().tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(
      TextField,
    ).waitUntilVisible(timeout: const Duration(seconds: 30)).enterText('RRW1');
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    // The period counted, on its button.
    await $(
      RegExp(r'^\d{1,2} [A-Z][a-z]{2} to \d{1,2} [A-Z][a-z]{2}$'),
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    await $(RegExp('^RRW1 · ')).scrollTo().tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    final sheet = $(BottomSheet);
    final title = sheet.$(RegExp(r'^RRW1: \d+ forms? not filled$')).text!;
    final dates = [
      for (final tile in $.tester.widgetList<ListTile>(
        sheet.$(ListTile).finder,
      ))
        (tile.title! as Text).data!,
    ];
    if (title.split(' ')[1] != '${dates.length}' || dates.isEmpty) {
      throw StateError('"$title" but the sheet lists $dates');
    }
    // The sheet is not a page of the router, so popRoute cannot close it.
    Navigator.of($.tester.element(sheet.finder)).pop();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $('Remind').scrollTo().tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    final dialog = $(AlertDialog);
    for (final date in dates) {
      await dialog
          .$(RegExp('RRW1[\\s\\S]*(?<!\\d)$date'))
          .waitUntilVisible(timeout: const Duration(seconds: 30));
    }
    await dialog.$('Cancel').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  });
}
