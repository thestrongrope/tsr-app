import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/teacher_surface_screen.dart';

/// Persona journey: a class's MCQ Management list loads its further pages on
/// scrolling, and its search finds an MCQ that no loaded page holds.
///
/// The gents admin teaches MSC1, which has 25 MCQs, five more than one page
/// (db/synthetic/patrol-mcq-answers.sql). "Patrol older quiz 1" is the last.
/// It writes nothing.
void main() {
  patrolAppTest(
    'the MCQ list scrolls past its first page and can be searched',
    ($) async {
      await signInAs($, Persona.gentsAdmin);
      final teacher = TeacherSurfaceScreenObject($);

      await refreshHome($);
      await openMyClasses($);
      await openClassFromList($, 'MSC1');
      await teacher.mcqManageTile.scrollTo();
      await teacher.mcqManageTile.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $('Patrol answers quiz').waitUntilVisible();

      // The last MCQ is on the second page: search it before any scrolling.
      expect(find.text('Patrol older quiz 1'), findsNothing);
      await $(TextField).enterText('older quiz 1');
      await $(
        'Patrol older quiz 1',
      ).waitUntilExists(timeout: const Duration(seconds: 30));
      expect(find.text('Patrol answers quiz'), findsNothing);

      await $(TextField).enterText('');
      await $('Patrol answers quiz').waitUntilVisible();
      expect(find.text('Patrol older quiz 1'), findsNothing);
      await $(
        'Patrol older quiz 1',
      ).scrollTo(view: find.byType(Scrollable).last, maxScrolls: 100);
    },
  );
}
