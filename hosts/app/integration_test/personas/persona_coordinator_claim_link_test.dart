import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/manage_class_screen.dart';

const _extraName = 'Persona Claim Share Student';
const _realMemberName = 'Persona Member';
const _shareButton = 'Share claim link';
const _shareAgainButton = 'Share a new claim link';
const _yearField = Key('student-birth-year');
const _year = '2014';

/// Persona journey: a class coordinator records an extra student's year of
/// birth (#410) and shares a claim link for them (#1136).
///
/// The persona fixture (scripts/persona-cohort.sql, section 10) puts an invented
/// extra student, "Persona Claim Share Student", in AYD1 and gives the
/// coordinator the link permission for their assigned class. On AYD1's Students
/// tab, as the coordinator:
///   - Edit student on a real member offers neither a year of birth nor Share
///     claim link;
///   - on the extra student the year is saved, shows with the approximate age
///     in the list, and is there again on the next edit;
///   - on the extra student it does, with no claim yet (AC1);
///   - tapping it opens the system share sheet (closed with Back), and Edit
///     student then shows an expiry date and offers a new link (AC3).
///
/// The member's side is persona_member_claim_link_test.dart. Writes a year and
/// one claim for the invented student; the teardown removes them. Sends nothing: the share sheet
/// is dismissed.
///
/// Assertions are Patrol waits or a thrown `StateError`, never `expect`: a
/// failing `expect` inside a Patrol test hangs until the watchdog without
/// reporting its reason.
void main() {
  patrolAppTest(
    'coordinator records a year and shares a claim link for an extra student',
    ($) async {
      await signInAs($, Persona.coordinator);
      final manage = ManageClassScreenObject($);

      await refreshHome($);
      await openMyClasses($);
      await manage.manageClassTile.waitUntilVisible();
      await manage.manageClassTile.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await manage.studentsTab.waitUntilVisible();
      await manage.studentsTab.tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 10));
      await manage.activeSegment.waitUntilVisible();

      Future<void> openEdit(String name) async {
        final row = $(ListTile).containing(name);
        await row.scrollTo(view: $(ListView).$(Scrollable));
        await row.$(PopupMenuButton<String>).tap();
        await $.pumpAndSettle(timeout: const Duration(seconds: 10));
        await manage.editItem.tap();
        await $.pumpAndSettle(timeout: const Duration(seconds: 10));
        await $('Edit student').waitUntilVisible();
      }

      // A real member: no year of birth, no claim link.
      await openEdit(_realMemberName);
      if ($(_yearField).exists) {
        throw StateError(
          'a member who signed in was asked for a year of birth',
        );
      }
      if ($(_shareButton).exists) {
        throw StateError('a member who signed in was offered a claim link');
      }
      await $('Cancel').tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 10));

      // The extra student: record the year, see it in the list.
      await openEdit(_extraName);
      await $(_yearField).scrollTo(view: $(AlertDialog).$(Scrollable));
      await $(_yearField).enterText(_year);
      await $('Save').tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));
      await $(
        find.textContaining('Born $_year (about '),
      ).waitUntilVisible(timeout: const Duration(seconds: 30));

      // It is there on the next edit.
      await openEdit(_extraName);
      await $(_yearField).scrollTo(view: $(AlertDialog).$(Scrollable));
      if (!$(TextField).containing(_year).exists) {
        throw StateError('the saved year of birth is not in the edit form');
      }
      await $('Cancel').tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 10));

      // No claim yet, then share one.
      await openEdit(_extraName);
      await $(_shareButton).scrollTo(view: $(AlertDialog).$(Scrollable));
      await $(
        _shareButton,
      ).waitUntilVisible(timeout: const Duration(seconds: 30));
      await $(_shareButton).tap();
      await $.pumpAndSettle(timeout: const Duration(seconds: 30));

      // The system share sheet is up: close it, then Edit student shows the claim.
      await closeShareSheet($);
      await $.pumpAndSettle(timeout: const Duration(seconds: 10));
      await $(
        find.textContaining('Expires on'),
      ).waitUntilVisible(timeout: const Duration(seconds: 30));
      await $(_shareAgainButton).waitUntilVisible();
    },
  );
}
