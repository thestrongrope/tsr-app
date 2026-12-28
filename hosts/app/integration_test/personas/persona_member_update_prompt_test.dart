import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/class_list_screen.dart';

/// Persona journey: an update waits whose notes are for teachers and admins, so
/// a member who only attends a class is not asked, signed out or in, and finds
/// every note under What's new (issue 470, APPVER-R19, R22, RELNOTES-R6).
///
/// Needs a lane started with TSR_PATROL_CATALOG=db/synthetic/patrol-app-versions.json
/// (tools/patrol-lane.sh). That the prompt does appear for someone else on the
/// same lane is persona_ladies_teacher_update_prompt_test.dart.
void main() {
  patrolAppTest('a member is not asked about an update for teachers', (
    $,
  ) async {
    await signInAs($, Persona.member);
    await refreshHome($);
    await ClassListScreenObject($).demoClassCard.scrollTo();
    expect($('Update available'), findsNothing);

    await openTab($, 'Me');
    expect($('Update available'), findsNothing);

    await pushRoute($, '/release-notes');
    await $('Patrol note for teachers').waitUntilVisible();
    expect($('Patrol note for admins'), findsOneWidget);
    expect($('Patrol small note'), findsOneWidget);
  });
}
