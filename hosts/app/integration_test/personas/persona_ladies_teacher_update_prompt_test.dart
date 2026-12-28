import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: the same waiting update as in
/// persona_member_update_prompt_test.dart is offered to a teacher once they
/// have signed in, with the note for teachers and no other (issue 470,
/// APPVER-R19, R21, R22). Later closes it and Home works.
///
/// Needs a lane started with TSR_PATROL_CATALOG=db/synthetic/patrol-app-versions.json
/// (tools/patrol-lane.sh).
void main() {
  patrolAppTest('a teacher is offered the update with the teachers\' note', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);

    await $(
      'Update available',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    expect($("What's new in 99.0.0"), findsOneWidget);
    expect($('•  Patrol note for teachers'), findsOneWidget);
    expect($('•  Patrol note for admins'), findsNothing);
    expect($('•  Patrol small note'), findsNothing);

    await $('Later').tap();
    await $.pumpAndSettle();
    expect($('Update available'), findsNothing);

    await refreshHome($);
    await openTab($, 'Me');
    expect($('Update available'), findsNothing);
  });
}
