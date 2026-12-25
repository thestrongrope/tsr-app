import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey (issue 402): the counts on Class Conduction cover every
/// record of the class.
///
/// RTM1 has 25 records (db/synthetic/patrol-dec-21-pieces.sql), 22 of them
/// conducted. The screen loads the newest 20, which hold only one of the three
/// missed ones, so counting the loaded ones would show 19 and 1.
void main() {
  patrolAppTest('the conduction counts add up to the total', ($) async {
    await signInAs($, Persona.ladiesTeacher);
    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'RTM1');

    await $('Class Conduction').scrollTo();
    await $('Class Conduction').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $('Add Record').waitUntilVisible();

    for (final (label, value) in const [
      ('Total', '25'),
      ('Conducted', '22'),
      ('Missed', '3'),
    ]) {
      final chip = find.ancestor(
        of: find.text(value),
        matching: find.byType(Column),
      );
      expect(
        find.descendant(of: chip.first, matching: find.text(label)),
        findsOneWidget,
        reason: '$label $value',
      );
    }
  });
}
