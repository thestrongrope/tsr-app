import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';

/// Persona journey of syllabus hard copies (issue 400): the teacher of RTM1
/// asks for printed copies from the class page; the finance persona, who holds
/// the handling right by a named grant and nothing else in Manage, fulfils the
/// request with a note; the teacher reads the outcome.
///
/// Fixture: db/synthetic/patrol-syllabus-copies.sql, loaded for this journey
/// only. RTM1 has one active student, so the form starts with one copy.
void main() {
  patrolAppTest('a teacher asks for hard copies and a handler fulfils them', (
    $,
  ) async {
    const settle = Duration(seconds: 30);
    const subject = 'Patrol Hard Copy Reader';

    Future<void> openHardCopies() async {
      await refreshHome($);
      await openMyClasses($);
      await openClassFromList($, 'RTM1');
      await $('Syllabus hard copies').scrollTo();
      await $('Syllabus hard copies').tap();
      await $.pumpAndSettle(timeout: settle);
    }

    Future<void> signOut() async {
      final container = ProviderScope.containerOf(
        $.tester.element(find.byType(Scaffold).first),
      );
      await container.read(authStateProvider.notifier).signOut();
      await $.pumpAndSettle(timeout: settle);
    }

    await signInAs($, Persona.ladiesTeacher);
    await openHardCopies();
    await $('No requests yet.').waitUntilVisible(timeout: settle);
    final copies = $(const ValueKey('copies-number'));
    expect($.tester.widget<TextFormField>(copies).controller?.text, '1');

    await $(DropdownButtonFormField<int>).tap();
    await $.pumpAndSettle(timeout: settle);
    await $(subject).last.tap();
    await $.pumpAndSettle(timeout: settle);
    await copies.enterText('12');
    FocusManager.instance.primaryFocus?.unfocus();
    await $('Request copies').scrollTo();
    await $('Request copies').tap();
    await $.pumpAndSettle(timeout: settle);
    await $('12 copies').scrollTo();
    expect($('Cancel request'), findsOneWidget);
    await signOut();

    await signInAs($, Persona.finance);
    await AdminSurfaceScreenObject($).manageTab.waitUntilVisible();
    await AdminSurfaceScreenObject($).manageTab.tap();
    await $.pumpAndSettle(timeout: settle);
    final card = $(const ValueKey<String>('syllabus-copies'));
    await card.scrollTo();
    await card.tap();
    await $.pumpAndSettle(timeout: settle);
    await $(RegExp('^RTM1 · ')).waitUntilVisible(timeout: settle);
    expect($(subject), findsOneWidget);
    await $('Fulfil').tap();
    await $.pumpAndSettle(timeout: settle);
    await $(const ValueKey('copies-closing-note')).enterText('Left at hall');
    await $('Mark fulfilled').tap();
    await $('Reply: Left at hall').waitUntilVisible(timeout: settle);
    expect($('Fulfil'), findsNothing);
    await signOut();

    await signInAs($, Persona.ladiesTeacher);
    await openHardCopies();
    await $('Reply: Left at hall').scrollTo();
    expect($(RegExp('^Fulfilled by ')), findsOneWidget);
    expect($('Cancel request'), findsNothing);
  });
}
