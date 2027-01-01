import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a teacher sees where the class's recitation stopped, on the
/// class dashboard and on a new class (conduction) form.
///
/// The ladies teacher teaches RTM1, whose latest conducted session records
/// surah 2, verse 5 (an older one records surah 1; a newer one was not
/// conducted; db/synthetic/patrol-dec-21-pieces.sql). The line "Last recited:
/// ..., verse 5" shows on the dashboard and on the Add Conduction form, whose
/// verse field starts on verse 5 (the surah is the class's last one). It writes nothing: the form is never saved.
void main() {
  patrolAppTest(
    'a teacher sees the last recitation on the dashboard and form',
    ($) async {
      await signInAs($, Persona.ladiesTeacher);
      await refreshHome($);
      await openMyClasses($);
      await openClassFromList($, 'RTM1');

      final line = $(const ValueKey('last-recitation'));
      await line.waitUntilVisible(timeout: const Duration(seconds: 30));
      expect(
        (line.evaluate().single.widget as Text).data,
        matches(RegExp(r'^Last recited: .+, verse 5$')),
      );

      await $('Class Conduction').scrollTo();
      await $('Class Conduction').tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $('Add Record').waitUntilVisible();
      await $('Add Record').tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $(AppBar).$('Add Conduction').waitUntilVisible();

      final formLine = $(const ValueKey('last-recitation'));
      await formLine.scrollTo();
      expect(
        (formLine.evaluate().single.widget as Text).data,
        matches(RegExp(r'^Last recited: .+, verse 5$')),
      );

      final verse = find.byKey(const ValueKey('quran-verse'));
      await $(verse).scrollTo();
      expect(
        $(verse).$('5'),
        findsOneWidget,
        reason: 'the verse of a new class starts on the last recited one',
      );

      await $(verse).enterText('7');
      expect($(verse).$('7'), findsOneWidget, reason: 'a verse is typed');
    },
  );
}
