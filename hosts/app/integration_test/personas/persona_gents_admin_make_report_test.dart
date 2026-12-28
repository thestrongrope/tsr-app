import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/report_make_screen.dart';

/// Persona journey (526): the gents admin makes a report, sees its preview,
/// saves it, shares it, finds it on Reports and deletes it.
void main() {
  patrolAppTest('a gents admin makes, shares and deletes a report', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final admin = AdminSurfaceScreenObject($);
    final make = ReportMakeScreenObject($);
    const title = 'Journey report';
    Future<void> settle() =>
        $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await settle();
    await admin.reportsCard.tap();
    await settle();

    await make.makeButton.tap();
    await settle();
    await make.titleField.enterText(title);
    await make.column('Held').scrollTo();
    await make.column('Held').tap();
    await settle();
    await make.previewButton.scrollTo();
    await make.previewButton.tap();
    await settle();
    await make.previewHeading.waitUntilExists();

    await make.saveButton.tap();
    await settle();
    await make.reportTitle(title).waitUntilVisible();

    await make.more.tap();
    await settle();
    await make.menu('Share with staff').tap();
    await settle();
    await make.confirm('Share').tap();
    await settle();

    // Back to the list, which now has it.
    await popRoute($);
    await make.card(title).waitUntilVisible();
    expect($('Made by you, shared with staff'), findsOneWidget);
    await make.card(title).tap();
    await settle();

    await make.more.tap();
    await settle();
    await make.menu('Delete').tap();
    await settle();
    await make.confirm('Delete').tap();
    await settle();
    await make.makeButton.waitUntilVisible();
    expect(make.card(title), findsNothing);
  });
}
