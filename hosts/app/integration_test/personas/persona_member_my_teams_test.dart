import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/teams_screen.dart';

/// Persona journey of a member's own teams (issue 200). The persona member sees
/// "My teams" on Me: their position, whom they stand in for and, as a stand-in,
/// the group with its teams, people and lead. The persona coordinator chooses,
/// changes and removes their own stand-in there, and reads the member as a
/// stand-in in the group. The finance persona, in no team, has no such row.
///
/// Fixture: db/synthetic/patrol-teams.sql, loaded for this journey only.
void main() {
  patrolAppTest('members see their teams, and a coordinator keeps a stand-in', (
    $,
  ) async {
    const settle = Duration(seconds: 30);
    final teams = TeamsScreenObject($);

    Future<void> openMyTeams(Persona persona) async {
      await signInAs($, persona);
      await openTab($, 'Me');
      await teams.myTeamsRow.scrollTo();
      await teams.myTeamsRow.tap();
      await $.pumpAndSettle(timeout: settle);
      await teams.myTeamsTitle.waitUntilVisible();
      await $('Patrol Reading Desk').waitUntilVisible(timeout: settle);
    }

    Future<void> signOut() async {
      final container = ProviderScope.containerOf(
        $.tester.element(find.byType(Scaffold).first),
      );
      await container.read(authStateProvider.notifier).signOut();
      await $.pumpAndSettle(timeout: settle);
    }

    Future<void> reach(PatrolFinder target) =>
        target.scrollTo(view: teams.page, maxScrolls: 60);

    // The member, a stand-in for the gents admin.
    await openMyTeams(Persona.member);
    expect($('Gents · You are: Data administrator'), findsOneWidget);
    await reach($('You stand in for Persona Gents Admin'));
    await reach($('Teams: Patrol Reading Desk, Patrol Writing Desk'));
    await reach($('Persona Gents Admin'));
    expect($('Patrol Circle'), findsOneWidget);
    expect($('Lead'), findsOneWidget);
    expect($('Persona Member'), findsNothing);
    await signOut();

    // The coordinator of Reading Desk keeps their own stand-in.
    await openMyTeams(Persona.coordinator);
    Future<void> choose(String button, String name) async {
      await reach($(button));
      await $(button).tap();
      await $(SimpleDialogOption).$(name).tap();
      await $('Your stand-in: $name').waitUntilVisible(timeout: settle);
    }

    await reach($('No stand-in'));
    await choose('Choose stand-in', 'Persona Member');
    await choose('Change stand-in', 'Persona Link Member');
    await reach($('Remove stand-in'));
    await $('Remove stand-in').tap();
    await $(TextButton).$('Remove stand-in').tap();
    await $('No stand-in').waitUntilVisible(timeout: settle);
    await reach($('Persona Member, for Persona Gents Admin'));
    await signOut();

    await signInAs($, Persona.finance);
    await openTab($, 'Me');
    // The row would sit above About.
    await $('About').scrollTo();
    expect(teams.myTeamsRow, findsNothing);
  });
}
