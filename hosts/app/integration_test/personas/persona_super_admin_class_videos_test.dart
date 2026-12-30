import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/class_list_screen.dart';

/// Persona journey: a super admin who teaches a class and is class admin of
/// none sees all three how-to videos on Home (#341).
///
/// tools/patrol-lane.sh gives the super admin the class HTC1 for this journey
/// only. The videos open outside the app, so the journey only looks.
void main() {
  patrolAppTest('a super admin sees all three class videos', ($) async {
    await signInAs($, Persona.superAdmin);
    await refreshHome($);
    final classes = ClassListScreenObject($);

    await classes.classFormsVideoButton.scrollTo();
    await classes.mcqVideoButton.waitUntilExists();
    await classes.classAdminTourButton.scrollTo();
    await classes.classAdminTourButton.waitUntilVisible();
    expect(classes.classAdminTourButton, findsOneWidget);
  });
}
