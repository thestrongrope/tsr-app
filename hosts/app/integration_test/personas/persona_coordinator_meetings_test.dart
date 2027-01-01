import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/meetings_screen.dart';
import '../screens/teams_screen.dart';

/// Persona journey of team meetings (issue 200). The persona coordinator
/// schedules a weekly meeting of their team and sees today's in the calendar's
/// Day view, then enters yesterday's meeting of the group they lead and records
/// it. The persona member, a stand-in in that group, opens it from the calendar
/// and reads the minutes, with no buttons.
///
/// Fixture: db/synthetic/patrol-teams.sql, loaded for this journey and My teams.
void main() {
  patrolAppTest('a meeting is scheduled, recorded and read', ($) async {
    const settle = Duration(seconds: 30);
    const minutes = 'Patrol minutes: we agreed on the reading list.';
    final meetings = MeetingsScreenObject($);
    final teams = TeamsScreenObject($);

    Future<void> settled() => $.pumpAndSettle(timeout: settle);
    Future<void> reach(PatrolFinder target) =>
        target.scrollTo(view: teams.page, maxScrolls: 60);
    Future<void> press(PatrolFinder target) async {
      await reach(target);
      await target.tap();
      await settled();
    }

    Future<void> openMyTeams() async {
      await openTab($, 'Me');
      await press(teams.myTeamsRow);
      await $('Patrol Reading Desk').waitUntilVisible(timeout: settle);
    }

    Future<void> openDayView() async {
      await pushRoute($, AppRoutes.eventCalendar);
      await press(meetings.dayView);
    }

    await signInAs($, Persona.coordinator);
    await openMyTeams();

    // Every week from today.
    await press(meetings.scheduleForTeam);
    await press(meetings.repeat);
    await meetings.everyWeek.last.tap();
    await settled();
    await press(meetings.schedule);
    await meetings.change.waitUntilVisible(timeout: settle);
    await teams.back.tap();
    await settled();
    await reach($('Coming meetings'));

    // Yesterday's meeting of the group, entered and recorded afterwards.
    final yesterday = DateTime.now().subtract(const Duration(days: 1));
    await press(meetings.scheduleForGroup);
    await press(meetings.date);
    await press(meetings.dateByTyping);
    await meetings.dateField.enterText(
      DateFormat('MM/dd/yyyy').format(yesterday),
    );
    await meetings.dateDone.tap();
    await settled();
    await press(meetings.schedule);
    await press(meetings.record);
    await press(meetings.markPresent('Persona Member'));
    await reach(meetings.minutes);
    await meetings.minutes.enterText(minutes);
    await press(meetings.save);
    await $(minutes).scrollTo();
    await teams.back.tap();
    await settled();

    await openDayView();
    expect(meetings.inHours('Patrol Reading Desk'), findsOneWidget);

    final container = ProviderScope.containerOf(
      $.tester.element(find.byType(Scaffold).first),
    );
    await container.read(authStateProvider.notifier).signOut();
    await settled();

    await signInAs($, Persona.member);
    await openDayView();
    await meetings.previousDay.tap();
    await settled();
    await $.tester.ensureVisible(meetings.inHours('Patrol Circle'));
    await $.tester.tap(meetings.inHours('Patrol Circle'));
    await settled();
    await $(minutes).scrollTo();
    expect(meetings.change, findsNothing);
    expect(meetings.cancel, findsNothing);
    expect(meetings.record, findsNothing);
    expect(meetings.add, findsNothing);
  });
}
