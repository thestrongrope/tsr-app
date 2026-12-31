import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/teams_screen.dart';

/// Persona journey of a member's own teams (issue 200): the persona member sees
/// "My teams" on Me, their position and the others; the finance persona, who is
/// in no team, has no such row.
///
/// Fixture: db/synthetic/patrol-teams.sql, loaded for this journey only.
void main() {
  patrolAppTest('a member sees their team, and one in no team has no row', (
    $,
  ) async {
    const settle = Duration(seconds: 30);
    final teams = TeamsScreenObject($);

    await signInAs($, Persona.member);
    await openTab($, 'Me');
    await teams.myTeamsRow.scrollTo();
    await teams.myTeamsRow.tap();
    await $.pumpAndSettle(timeout: settle);
    await teams.myTeamsTitle.waitUntilVisible();
    await $('Patrol Reading Desk').waitUntilVisible(timeout: settle);
    expect($('Gents · You are: Data administrator'), findsOneWidget);
    expect($('Persona Coordinator'), findsOneWidget);
    expect($('Coordinator'), findsOneWidget);
    expect($('Persona Member'), findsNothing);

    final container = ProviderScope.containerOf(
      $.tester.element(find.byType(Scaffold).first),
    );
    await container.read(authStateProvider.notifier).signOut();
    await $.pumpAndSettle(timeout: settle);

    await signInAs($, Persona.finance);
    await openTab($, 'Me');
    // The row would sit above About.
    await $('About').scrollTo();
    expect(teams.myTeamsRow, findsNothing);
  });
}
