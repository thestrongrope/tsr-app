import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/teams_screen.dart';

/// The member numbers of the invented "Persona Reg Gents Place" and "Persona
/// Link Member": tools/patrol/run.sh reads them after seeding and passes them.
const _first = String.fromEnvironment('TSR_PERSONA_ENROL_TOKEN');
const _second = String.fromEnvironment('TSR_PERSONA_LINK_MEMBER_TOKEN');

/// Persona journey of HR's teams and groups (issue 200): the super admin creates
/// two teams, finds a person by member number and adds them as coordinator, adds
/// a second, changes a position, chooses the second as the coordinator's
/// stand-in; makes a group of both teams, sees the coordinator and the stand-in
/// among its people, chooses a lead; closes the group, removes the second (the
/// stand-in ends with that) and closes both teams.
///
/// Writes only its own teams and group, under names of this run, and closes
/// them.
void main() {
  patrolAppTest('super admin keeps teams and a group', ($) async {
    if (_first.isEmpty || _second.isEmpty) {
      throw StateError(
        'The persona member numbers are empty. Run the journey via '
        'tools/patrol-lane.sh run-personas.',
      );
    }
    const settle = Duration(seconds: 30);
    final run = DateTime.now().millisecondsSinceEpoch % 100000;
    final desk = 'Patrol Desk $run';
    final bench = 'Patrol Bench $run';
    final circle = 'Patrol Ring $run';
    final admin = AdminSurfaceScreenObject($);
    final teams = TeamsScreenObject($);

    /// Scrolls the page until [target] can be tapped; [up] when it is above.
    Future<void> reach(PatrolFinder target, {bool up = false}) =>
        target.scrollTo(
          view: teams.page,
          scrollDirection: up ? AxisDirection.up : AxisDirection.down,
          maxScrolls: 60,
        );

    Future<void> tap(PatrolFinder target, {bool up = false}) async {
      await reach(target, up: up);
      await target.tap();
      await $.pumpAndSettle(timeout: settle);
    }

    await signInAs($, Persona.superAdmin);
    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: settle);
    await $('This week').waitUntilVisible(timeout: const Duration(seconds: 60));
    await teams.card.scrollTo(maxScrolls: 60);
    await teams.card.tap();
    await $.pumpAndSettle(timeout: settle);
    await teams.title.waitUntilVisible();

    for (final name in [desk, bench]) {
      await teams.newTeam.waitUntilVisible(timeout: settle);
      await tap(teams.newTeam, up: true);
      await teams.nameField.enterText(name);
      await teams.create.tap();
      await $.pumpAndSettle(timeout: settle);
    }

    await tap($(desk));

    Future<void> add(String token, String position) async {
      await tap(teams.addPerson, up: true);
      await teams.search.enterText(token);
      await teams.found(token).waitUntilVisible(timeout: settle);
      expect(teams.found(token).$('Member number $token'), findsOneWidget);
      await teams.found(token).tap();
      await $(position).tap();
      await teams.member(token).waitUntilExists(timeout: settle);
    }

    await add(_first, 'Coordinator');
    await add(_second, 'Member');
    expect($('Coordinators'), findsOneWidget);

    await tap(teams.memberMenu(_second));
    await $('Change position').tap();
    await $('Data administrator').tap();
    await $('Data administrators').waitUntilExists(timeout: settle);

    // The second stands in for the coordinator.
    const standIn = 'Persona Link Member';
    await tap(teams.memberMenu(_first), up: true);
    await $('Choose stand-in').tap();
    await $(SimpleDialogOption).$(standIn).tap();
    await $('Stand-in: $standIn').waitUntilVisible(timeout: settle);
    await teams.back.tap();
    await $.pumpAndSettle(timeout: settle);

    // The group of both teams.
    await teams.groupsTab.tap();
    await $.pumpAndSettle(timeout: settle);
    await tap(teams.newGroup);
    await teams.nameField.enterText(circle);
    FocusManager.instance.primaryFocus?.unfocus();
    await $.pumpAndSettle(timeout: settle);
    await tap($(desk));
    await tap($(bench));
    await tap(teams.saveGroup, up: true);

    await tap($(circle));
    await reach(teams.groupPerson(_first));
    expect($('Coordinator of $desk'), findsOneWidget);

    await reach($('$standIn, for Persona Reg Gents Place'));
    await tap(teams.chooseLead, up: true);
    await teams.search.enterText(_second);
    await teams.found(_second).waitUntilVisible(timeout: settle);
    await teams.found(_second).tap();
    await $.pumpAndSettle(timeout: settle);
    await reach(teams.groupPerson(_second));
    expect(teams.groupPerson(_second).$('Lead'), findsOneWidget);

    await tap(teams.closeGroup, up: true);
    await $(RegExp('its teams stay as they are')).waitUntilVisible();
    await $(TextButton).$('Close group').tap();
    await $.pumpAndSettle(timeout: settle);
    expect($(circle), findsNothing);

    await teams.teamsTab.tap();
    await $.pumpAndSettle(timeout: settle);
    await tap($(desk));
    await tap(teams.memberMenu(_second));
    await $('Remove').tap();
    await $(TextButton).$('Remove').tap();
    await $.pumpAndSettle(timeout: settle);
    expect(teams.member(_second), findsNothing);
    expect($('Stand-in: $standIn'), findsNothing);
    await teams.back.tap();
    await $.pumpAndSettle(timeout: settle);

    for (final name in [desk, bench]) {
      await tap($(name));
      await tap(teams.close, up: true);
      await $(RegExp('cannot be opened again')).waitUntilVisible();
      await $(TextButton).$('Close team').tap();
      await $.pumpAndSettle(timeout: settle);
      expect($(name), findsNothing);
    }
  });
}
