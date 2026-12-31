import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/teams_screen.dart';

/// The member numbers of the invented "Persona Reg Gents Place" and "Persona
/// Link Member": tools/patrol/run.sh reads them after seeding and passes them.
const _first = String.fromEnvironment('TSR_PERSONA_ENROL_TOKEN');
const _second = String.fromEnvironment('TSR_PERSONA_LINK_MEMBER_TOKEN');

/// Persona journey of HR's teams (issue 200): the super admin creates a team,
/// finds a person by member number and adds them as coordinator, adds a second,
/// changes a position, removes one and closes the team.
///
/// Writes only its own team, under a name of this run, and closes it.
void main() {
  patrolAppTest('super admin keeps a team and its members', ($) async {
    if (_first.isEmpty || _second.isEmpty) {
      throw StateError(
        'The persona member numbers are empty. Run the journey via '
        'tools/patrol-lane.sh run-personas.',
      );
    }
    const settle = Duration(seconds: 30);
    final name =
        'Patrol Desk ${DateTime.now().millisecondsSinceEpoch % 100000}';
    final admin = AdminSurfaceScreenObject($);
    final teams = TeamsScreenObject($);

    await signInAs($, Persona.superAdmin);
    await refreshHome($);
    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: settle);
    await $('This week').waitUntilVisible(timeout: const Duration(seconds: 60));
    await teams.card.scrollTo(maxScrolls: 60, step: 300);
    await teams.card.tap();
    await $.pumpAndSettle(timeout: settle);
    await teams.title.waitUntilVisible();

    await teams.newTeam.waitUntilVisible(timeout: settle);
    await teams.newTeam.tap();
    await teams.nameField.enterText(name);
    await teams.create.tap();
    await $.pumpAndSettle(timeout: settle);
    await $(name).scrollTo();
    await $(name).tap();
    await $.pumpAndSettle(timeout: settle);

    Future<void> add(String token, String position) async {
      await teams.addPerson.tap();
      await $.pumpAndSettle(timeout: settle);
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

    await teams.memberMenu(_second).scrollTo();
    await teams.memberMenu(_second).tap();
    await $('Change position').tap();
    await $('Data administrator').tap();
    await $('Data administrators').waitUntilExists(timeout: settle);

    await teams.memberMenu(_second).scrollTo();
    await teams.memberMenu(_second).tap();
    await $('Remove').tap();
    await $(TextButton).$('Remove').tap();
    await $.pumpAndSettle(timeout: settle);
    expect(teams.member(_second), findsNothing);
    expect(teams.member(_first), findsOneWidget);

    await teams.close.scrollTo();
    await teams.close.tap();
    await $(RegExp('cannot be opened again')).waitUntilVisible();
    await $(TextButton).$('Close team').tap();
    await teams.title.waitUntilVisible(timeout: settle);
    expect($(name), findsNothing);
  });
}
