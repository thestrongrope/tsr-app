import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/my_queries_screen.dart';
import '../screens/report_make_screen.dart';

/// Persona journey (535, 621): a coordinator, who may open reports but not
/// share them, makes and saves a report, gives it a short name on My queries,
/// opens it, refreshes it and changes its level, then opens that run again
/// from the history, removes the run and the entry, renames the report and
/// removes it.
///
/// Needs the persona cohort only, and a server with the history. It removes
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
    const search = 'demo';
    await queries.searchBox.enterText(search);
    // The box waits for the typing to stop, then asks.
    await Future<void>.delayed(const Duration(seconds: 1));
    await settle();
    expect(queries.reportFailed, findsNothing);
    await popRoute($);

    // The run with that search, opened again from the history.
    await queries.historyButton(title, 'Runs').scrollTo();
    await queries.historyButton(title, 'Runs').tap();
    await settle();
    await make.reportTitle(title).waitUntilVisible();
    final past = queries.runsWithSearch(search);
    await past.scrollTo();
    final pastKey = $.tester.widget<Card>(past.first).key!;
    await queries.run(pastKey).$(TextButton).$('Open').tap();
    await settle();
    await make.reportTitle(title).waitUntilVisible();
    final box = $.tester.widget<TextFormField>(queries.searchBox);
    expect(box.initialValue, search);
    expect(queries.reportFailed, findsNothing);
    await popRoute($);

    final remove = queries.run(pastKey).$(TextButton).$('Remove');
    await remove.scrollTo();
    await remove.tap();
    await settle();
    await queries.confirmRemove.tap();
    await settle();
    await _waitUntilNone($, queries.run(pastKey));
    await popRoute($);

    await queries.historyButton(title, 'Remove').scrollTo();
    await queries.historyButton(title, 'Remove').tap();
    await settle();
    await queries.confirmRemove.tap();
    await settle();
    await _waitUntilNone($, queries.history(title));

    await queries
        .button(title, 'Change short name')
        .scrollTo(scrollDirection: AxisDirection.up);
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

/// As [waitUntilGone], for a card: its text stays elsewhere on the page.
Future<void> _waitUntilNone(
  PatrolIntegrationTester $,
  PatrolFinder card,
) async {
  final deadline = DateTime.now().add(const Duration(seconds: 30));
  while (card.exists) {
    if (DateTime.now().isAfter(deadline)) fail('the card was still on screen');
    await Future<void>.delayed(const Duration(milliseconds: 500));
    await $.pump();
  }
}
