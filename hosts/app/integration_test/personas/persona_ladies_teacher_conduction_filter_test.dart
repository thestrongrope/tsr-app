import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey (issue 402): a teacher goes from the Missed figure to a
/// missed session, then narrows Class Conduction to a period.
///
/// RTM1 has 25 records, three of them missed, the newest 7 days old and the
/// other two over 200 days old (db/synthetic/patrol-dec-21-pieces.sql). Its
/// records are all editable (the fixture saves them now), so a missed one
/// opens the edit form; the read-only details are proven by the widget test.
/// The last 30 days hold three records, one of them missed. Writes nothing.
void main() {
  patrolAppTest('a teacher finds the missed sessions and narrows the period', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);
    await refreshHome($);
    await openMyClasses($);
    await openClassFromList($, 'RTM1');

    const load = Duration(seconds: 30);
    await $('Class Conduction').scrollTo();
    await $('Class Conduction').tap();
    await $.pumpAndSettle(timeout: load);
    await $('Add Record').waitUntilVisible();

    await $(const ValueKey('conduction-chip-missed')).tap();
    await $.pumpAndSettle(timeout: load);
    expect(find.text('Not Conducted'), findsNWidgets(3));

    await $('Patrol: not held').tap();
    await $.pumpAndSettle(timeout: load);
    await $(AppBar).$('Edit Conduction').waitUntilVisible(timeout: load);
    await popRoute($);
    await $('Add Record').waitUntilVisible(timeout: load);
    expect(find.text('Not Conducted'), findsNWidgets(3));

    final today = DateTime.now();
    final typed = DateFormat('MM/dd/yyyy');
    await $(const ValueKey('conduction-period')).tap();
    await $.pumpAndSettle(timeout: load);
    // The range picker's pencil turns the calendar into two text fields.
    await $(Icons.edit_outlined).tap();
    await $.pumpAndSettle(timeout: load);
    final fields = $(DateRangePickerDialog).$(TextField);
    await fields
        .at(0)
        .enterText(
          typed.format(DateTime(today.year, today.month, today.day - 30)),
        );
    await fields.at(1).enterText(typed.format(today));
    await $('OK').tap();
    await $.pumpAndSettle(timeout: load);

    _expectFigure('total', '3');
    _expectFigure('conducted', '2');
    _expectFigure('missed', '1');
    expect(find.text('Not Conducted'), findsOneWidget);

    await $(const ValueKey('conduction-chip-total')).tap();
    await $.pumpAndSettle(timeout: load);
    expect(
      find.text('Conducted'),
      findsNWidgets(3),
    ); // the figure and two cards
    expect(find.text('Not Conducted'), findsOneWidget);
  });
}

void _expectFigure(String name, String value) => expect(
  find.descendant(
    of: find.byKey(ValueKey('conduction-chip-$name')),
    matching: find.text(value),
  ),
  findsOneWidget,
  reason: '$name $value',
);
