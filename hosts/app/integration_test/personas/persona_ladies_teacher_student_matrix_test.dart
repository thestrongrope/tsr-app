import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/reports/models/student_matrix.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher without `reports:read` opens the Student Matrix
/// from her class page (MATRIX-R30, MATRIX-R36, MATRIX-R38) and the rows behind a
/// figure (FIG-R1, FIG-R3, FIG-R5).
///
/// The ladies teacher is a plain member (role 0) who teaches AYP1, whose one
/// student is Persona Teach Ladies (the persona fixture). The class page shows
/// "My students' progress"; it opens their own matrix, of that title, with a row for that student,
/// and choosing "Attendance %" in "Sort by" keeps the row. She attended 2 of the
/// class's 3 sessions (db/synthetic/patrol-matrix-sessions.sql): tapping her
/// 67% lists the 2 present ones and states the matrix's period. It writes
/// nothing.
void main() {
  patrolAppTest('a teacher sorts her students\' matrix and opens a figure', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);

    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'AYP1');

    await $("My students' progress").scrollTo();
    await $("My students' progress").tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(AppBar).$("My students' progress").waitUntilVisible();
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

    final period = $(RegExp(r'^\d{4}-\d{2}-\d{2} to \d{4}-\d{2}-\d{2}$')).text!;
    // The table scrolls both ways; no other figure of this teacher's rows is 67%.
    await $.tester.ensureVisible($('67%').finder);
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $('67%').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $('Present 2').waitUntilVisible(timeout: const Duration(seconds: 30));
    expect($('All 3'), findsOneWidget);
    expect($(period), findsOneWidget);
    // One card per present session, and no absent one.
    expect($('Present'), findsNWidgets(2));
    expect($('Absent'), findsNothing);
  });
}
