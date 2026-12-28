import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/my_queries_screen.dart';
import '../screens/report_make_screen.dart';

/// Persona journey (535): a coordinator, who may open reports but not share
/// them, makes and saves a report, gives it a short name on My queries, opens
/// it, refreshes it, renames it and removes it.
///
/// Needs the persona cohort only, and a server with short names. It removes
/// what it makes; the title and names differ each run, so a run that stopped
/// half way does not fail the next.
void main() {
  patrolAppTest('a coordinator saves a query and repeats it by a short name', (
    $,
  ) async {
    await signInAs($, Persona.coordinator);
    final admin = AdminSurfaceScreenObject($);
    final make = ReportMakeScreenObject($);
    final queries = MyQueriesScreenObject($);
    final run = DateTime.now().millisecondsSinceEpoch % 1000000;
    final title = 'Journey query $run';
    final first = 'jq-$run';
    final second = 'jq-$run-new';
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
    await make.saveButton.scrollTo();
    await make.saveButton.tap();
    await settle();
    await make.reportTitle(title).waitUntilVisible();
    await make.more.tap();
    await settle();
    expect(make.menu('Share with staff'), findsNothing);
    await $.tester.tapAt(const Offset(2, 2)); // the menu's barrier
    await settle();
    await popRoute($);

    await queries.openButton.tap();
    await settle();
    await queries.title.waitUntilVisible();

    await queries.button(title, 'Give a short name').scrollTo();
    await queries.button(title, 'Give a short name').tap();
    await settle();
    await queries.nameField.enterText(first);
    await queries.saveName.tap();
    await settle();
    await queries.shortName(first).scrollTo();

    await queries.button(title, 'Open').scrollTo();
    await queries.button(title, 'Open').tap();
    await settle();
    await make.reportTitle(title).waitUntilVisible();
    await queries.refresh.tap();
    await settle();
    await make.reportTitle(title).waitUntilVisible();
    expect(queries.reportFailed, findsNothing);
    await popRoute($);

    await queries.button(title, 'Change short name').scrollTo();
    await queries.button(title, 'Change short name').tap();
    await settle();
    await queries.nameField.enterText(second);
    await queries.saveName.tap();
    await settle();
    await queries.shortName(second).scrollTo();
    expect(queries.shortName(first), findsNothing);

    await queries.button(title, 'Remove').scrollTo();
    await queries.button(title, 'Remove').tap();
    await settle();
    await queries.confirmRemove.tap();
    await settle();
    await waitUntilGone($, title);
  });
}
