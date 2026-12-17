import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/conduction_screen.dart';
import '../screens/teacher_surface_screen.dart';

/// Persona journey: the attendance sheet shows each student's token (ATT-R1).
///
/// The gents admin teaches PFC1 (db/synthetic/patrol-teacher-reminders.sql),
/// whose two students are tokens 905101 and 905102. From the class page the
/// teacher opens Class Conduction and Add Record, and each student's row shows
/// the name and "Token" and the number. It writes nothing (the form is left unsaved).
void main() {
  patrolAppTest(
    'a teacher sees each student\'s token on the attendance sheet',
    ($) async {
      await signInAs($, Persona.gentsAdmin);
      final teacher = TeacherSurfaceScreenObject($);
      final conduction = ConductionScreenObject($);

      await refreshHome($);
      await openMyClasses($);
      await openClassFromList($, 'PFC1');

      await teacher.conductionTile.scrollTo();
      await teacher.conductionTile.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await conduction.addRecordButton.waitUntilVisible(
        timeout: const Duration(seconds: 30),
      );
      await conduction.addRecordButton.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));

      await conduction.studentNamed('Pending Student One').scrollTo();
      await $('Token 905101').scrollTo();
      await $('Pending Student Two').scrollTo();
      await $('Token 905102').scrollTo();
    },
  );
}
