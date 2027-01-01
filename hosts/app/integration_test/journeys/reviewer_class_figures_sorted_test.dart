import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/reviewer_session.dart';
import '../screens/class_list_screen.dart';

/// A class's Student performance lists the highest attendance first (#403).
/// Reads only.
void main() {
  patrolAppTest('the students of a class come highest attendance first', (
    $,
  ) async {
    await signInAsReviewer($);
    final classes = ClassListScreenObject($);

    await classes.demoClassCard.scrollTo();
    await classes.demoClassCard.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $('Student Performance').scrollTo();
    await $('Student Performance').tap();
    await $(AppBar).$('Student performance').waitUntilVisible();
    await $(RegExp(r'^Token \d+$')).first.waitUntilVisible();

    final shown = [
      for (final text in find.textContaining('%').evaluate())
        int.parse((text.widget as Text).data!.replaceAll('%', '')),
    ];
    expect(shown.toSet().length, greaterThan(1), reason: 'figures that differ');
    expect(shown, [...shown]..sort((a, b) => b.compareTo(a)));
  });
}
