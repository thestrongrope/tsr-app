import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/conduction_screen.dart';

/// Persona journey (issue 385): a teacher records whether a class met in person
/// or online.
///
/// The ladies teacher teaches RTM1, an Offline class (db/synthetic/
/// patrol-dec-21-pieces.sql). A new class form is preset to "In person"; she
/// changes it to "Online", fills the least a conducted session needs (everyone
/// present, one subject with a topic), saves, and the session list shows
/// "Online" on the new card. The older sessions of RTM1 were recorded before
/// the kind existed and show nothing.
///
/// Writes one session of RTM1 dated today; the reset of the pieces fixture
/// removes it. Not run by the author: the simulator is shared.
void main() {
  patrolAppTest('a teacher records a session as online and sees it listed', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);
    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'RTM1');

    await $('Class Conduction').scrollTo();
    await $('Class Conduction').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $('Add Record').waitUntilVisible();
    await $('Add Record').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(AppBar).$('Add Conduction').waitUntilVisible();

    // Preset to the class's own format (RTM1 is Offline: "In person").
    final control = $(const ValueKey('session-kind'));
    await control.scrollTo();
    final preset = find.descendant(
      of: find.byKey(const ValueKey('session-kind')),
      matching: find.text('In person'),
    );
    expect(preset, findsOneWidget);
    expect(_chosen(), {'Offline'});

    // Change it to Online.
    await $('Online').tap();
    await $.pumpAndSettle();
    expect(_chosen(), {'Online'});

    final conduction = ConductionScreenObject($);
    await conduction.durationHour(1).scrollTo();
    await conduction.durationHour(1).tap();
    await conduction.durationTotal(60).waitUntilExists();

    // The least a conducted session needs: one topic per subject (the
    // subjects sit above the roster, so they come first), then everyone present.
    for (final subject in const [
      'Arabic',
      'Aqaed (Beliefs)',
      'Ahkam (Rulings)',
      'Akhlaq (Ethics)',
    ]) {
      final tile = $(subject);
      await tile.scrollTo();
      await tile.tap();
      await $.pumpAndSettle();
    }
    await $('Other').scrollTo();
    await $('Other').tap();
    await $.pumpAndSettle();
    await $(
      find.widgetWithText(TextFormField, 'Topic covered (required)...'),
    ).enterText('Patrol online session');
    await $.pumpAndSettle();
    await $('Select All').scrollTo();
    await $('Select All').tap();
    await $.pumpAndSettle();

    await $(AppBar).$('Save').tap();
    // RTM1 has standard MCQs it has not added, so the MCQ offer (issue 513)
    // comes first; the form stays busy behind it, so nothing settles till then.
    await $('Add an MCQ for this class?').waitUntilVisible();
    await $('Skip').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    // Back on the list: the new card carries "Online".
    await $('Add Record').waitUntilVisible();
    await $(
      const ValueKey('session-kind-label'),
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    await $('Online').waitUntilVisible();
  });
}

/// The kind the control shows as chosen.
Set<String> _chosen() =>
    (find.byKey(const ValueKey('session-kind')).evaluate().single.widget
            as SegmentedButton<String>)
        .selected;
