import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/teams_screen.dart';

/// Persona journey of the report of overdue meetings (issue 200): the super
/// admin sets how often a team should meet, sees it overdue in the Meetings tab
/// opens its attendance and then the held meeting.
///
/// Fixture: db/synthetic/patrol-teams.sql, which holds a meeting of Writing Desk
/// of 30 days ago and no rhythm.
void main() {
  patrolAppTest('super admin sets a rhythm and opens the overdue team', (
    $,
  ) async {
    const settle = Duration(seconds: 30);
    const desk = 'Patrol Writing Desk';
    final admin = AdminSurfaceScreenObject($);
    final teams = TeamsScreenObject($);

    Future<void> press(PatrolFinder target) async {
      await target.scrollTo(view: teams.page, maxScrolls: 60);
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

    await press($(desk));
    await press(teams.chooseRhythm);
    await teams.rhythm('Weekly').tap();
    await $.pumpAndSettle(timeout: settle);
    await $('Should meet: Weekly').waitUntilVisible(timeout: settle);
    await teams.back.tap();
    await $.pumpAndSettle(timeout: settle);

    await teams.meetingsTab.tap();
    await $.pumpAndSettle(timeout: settle);
    await $('Overdue').waitUntilVisible(timeout: settle);
    await press($(desk));

    await $('Attendance, last 12 months').waitUntilVisible(timeout: settle);
    await $('Meetings, last 12 months').scrollTo();
    await $('Held').scrollTo();
    await press($('Held'));
    await $('Came uninvited').scrollTo();
  });
}
