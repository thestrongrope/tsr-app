import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/widgets/guide_content.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: Home lists the classes a member teaches first, each with a
/// Guide button (#326, HOME-R1, HOME-R3).
///
/// The gents admin teaches HTC1 (db/synthetic/patrol-teacher-class.sql) and
/// manages AYD1 and AYD2 by role. On Home the taught class sits above the
/// managed one; tapping Guide on its card opens the level guide. A web view is a
/// platform view Patrol cannot inspect, so only the guide screen is checked.
/// It writes nothing.
void main() {
  patrolAppTest('a teacher sees the taught class first and opens its guide', (
    $,
  ) async {
    await signInAs($, Persona.gentsAdmin);
    await refreshHome($);

    // Home shows the taught class and then up to two managed ones, so the
    // first class code on the page is HTC1 and at least one other follows it.
    await $('HTC1').scrollTo();
    final codes = find.textContaining(RegExp(r'^[A-Z]{3}\d$'));
    expect(
      (codes.evaluate().first.widget as Text).data,
      'HTC1',
      reason: 'the taught class is listed before the managed ones',
    );
    expect(codes, findsAtLeastNWidgets(2));

    await $('HTC1').scrollTo();
    await $('Guide').first.scrollTo();
    await $('Guide').first.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await $(GuideBody).waitUntilVisible(timeout: const Duration(seconds: 30));
    expect(find.byType(GuideBody), findsOneWidget);
  });
}
