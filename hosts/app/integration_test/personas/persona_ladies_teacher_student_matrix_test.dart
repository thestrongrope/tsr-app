import 'package:flutter/material.dart';
import 'package:the_strong_rope/features/reports/models/student_matrix.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher without `reports:read` opens the Student Matrix
/// from her class page (MATRIX-R30, MATRIX-R36, MATRIX-R38).
///
/// The ladies teacher is a plain member (role 0) who teaches AYP1, whose one
/// student is Persona Teach Ladies (the persona fixture). The class page shows
/// "My students' progress"; it opens the matrix with a row for that student,
/// and choosing "Attendance %" in "Sort by" keeps the row. It writes nothing.
void main() {
  patrolAppTest('a teacher opens her students\' matrix and sorts it', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);

    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'AYP1');

    await $("My students' progress").scrollTo();
    await $("My students' progress").tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $('Student matrix').waitUntilVisible();
    await $(
      'Persona Teach Ladies',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    await $(DropdownButtonFormField<MatrixSort>).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $('Attendance %').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(
      'Persona Teach Ladies',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
  });
}
