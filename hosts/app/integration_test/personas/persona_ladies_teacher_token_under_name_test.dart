
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/teacher_surface_screen.dart';

/// Persona journey: MCQ scores and the class's student figures show "Token N"
/// under each student's name.
///
/// The ladies teacher teaches RTM1, whose one student, Patrol Roster Student
/// (906001), answered its published quiz (db/synthetic/patrol-dec-21-pieces.sql).
/// Both the quiz's scores list and the Student Performance table name the
/// student and give the token under the name. It writes nothing.
void main() {
  patrolAppTest(
    'MCQ scores and student figures show the token under the name',
    ($) async {
      await signInAs($, Persona.ladiesTeacher);
      final teacher = TeacherSurfaceScreenObject($);
      await refreshHome($);
      await openMyClasses($);
      await openClassFromList($, 'RTM1');

      await teacher.studentPerformanceTile.scrollTo();
      await teacher.studentPerformanceTile.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $(
        'Patrol Roster Student',
      ).waitUntilVisible(timeout: const Duration(seconds: 30));
      await $('Token 906001').waitUntilVisible();
      await popRoute($);
      await $.pumpAndSettle(timeout: const Duration(seconds: 10));

      await teacher.mcqManageTile.scrollTo();
      await teacher.mcqManageTile.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await teacher.mcqManageTitle.waitUntilVisible();
      await $('Scores').scrollTo();
      await $('Scores').tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $('Quiz Scores').waitUntilVisible();
      await $(
        'Patrol Roster Student',
      ).waitUntilVisible(timeout: const Duration(seconds: 30));
      await $('Token 906001').waitUntilVisible();
    },
  );
}
