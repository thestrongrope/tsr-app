import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey (issue 386): a member's classes stand in the same order on
/// Home and on the Classes tab: by level, then by the number in the code.
///
/// The ladies teacher teaches RTS1 (SALMAN), RTM1 (MIQDAD), and AYP1, AYX1 and
/// AYX2 (all AMMAR). Newest first, as before, gave AYX2 before AYP1.
/// It writes nothing.
const _order = ['RTS1', 'RTM1', 'AYP1', 'AYX1', 'AYX2'];

void main() {
  patrolAppTest('the classes stand in one order on Home and the Classes tab', (
    $,
  ) async {
    await signInAs($, Persona.ladiesTeacher);
    await refreshHome($);
    await $('RTS1').scrollTo();
    expect(_codesOnScreen(), _order);

    await openMyClasses($);
    await $('RTS1').waitUntilVisible();
    final built = _codesOnScreen();
    expect(built.length, greaterThan(1));
    expect(built, _order.take(built.length));
  });
}

/// The codes of [_order] the page has built, from top to bottom, once each.
List<String> _codesOnScreen() => {
  for (final element
      in find
          .byWidgetPredicate((w) => w is Text && _order.contains(w.data))
          .evaluate())
    (element.widget as Text).data!,
}.toList();
