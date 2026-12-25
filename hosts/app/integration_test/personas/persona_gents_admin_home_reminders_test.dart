import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/conduction_screen.dart';

/// Persona journey: Home reminds a teacher of pending conduction forms and of an
/// MCQ some students have not attempted (#329, HOME-R5, HOME-R7, HOME-R11,
/// HOME-R12).
///
/// The gents admin teaches PFC1 (db/synthetic/patrol-teacher-reminders.sql): it
/// meets every day and has no record, so forms are pending, and its quiz
/// "Patrol reminder quiz" was answered by one of its two students. A tap on the
/// forms row opens that class's conduction list; a tap on the MCQ row opens the
/// quiz's scores. It writes nothing.
void main() {
  patrolAppTest(
    'a teacher taps the reminders on Home and opens what they name',
    ($) async {
      await signInAs($, Persona.gentsAdmin);
      final conduction = ConductionScreenObject($);

      await refreshHome($);

      final forms = $(RegExp(r'^PFC1: \d+ forms? pending$'));
      await forms.waitUntilVisible(timeout: const Duration(seconds: 30));
      await forms.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await conduction.addRecordButton.waitUntilVisible(
        timeout: const Duration(seconds: 30),
      );

      await popRoute($);
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));

      final mcq = $('PFC1: Patrol reminder quiz: 1 student has not attempted');
      // The calendar and the "Jump back in" card can push the row below the screen.
      await mcq.scrollTo();
      await mcq.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $(
        'Quiz Scores',
      ).waitUntilVisible(timeout: const Duration(seconds: 30));
      await $(
        'Pending Student One',
      ).waitUntilVisible(timeout: const Duration(seconds: 30));
    },
  );
}
