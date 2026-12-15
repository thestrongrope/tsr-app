import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/teacher_surface_screen.dart';

/// Persona journey: a teacher opens one student's answers from the MCQ scores
/// (#325, MCQS-R3, MCQS-R7).
///
/// The gents admin teaches MSC1, whose published quiz "Patrol answers quiz" was
/// answered by Persona Member (db/synthetic/patrol-mcq-answers.sql). From the
/// class's MCQ Management list it opens Scores, taps the student, and the
/// answers page shows the name, a question and its correct answer. It writes
/// nothing.
void main() {
  patrolAppTest('a teacher opens a student\'s answers from the MCQ scores',
      ($) async {
    await signInAs($, Persona.gentsAdmin);
    final teacher = TeacherSurfaceScreenObject($);

    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'MSC1');

    await teacher.mcqManageTile.scrollTo();
    await teacher.mcqManageTile.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await teacher.mcqManageTitle.waitUntilVisible();

    await $('Scores').scrollTo();
    await $('Scores').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $('Quiz Scores').waitUntilVisible();

    await $('Persona Member').waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
    await $('Persona Member').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $('Student answers').waitUntilVisible();
    await $('Persona Member').waitUntilVisible();
    await $('Question 1: Right').waitUntilVisible();
    await $(RegExp(r'^Correct answer: ')).waitUntilVisible();
    expect($('Question 2: Wrong'), findsOneWidget);
  });
}
