import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/meetings/providers/meetings_provider.dart';
import 'package:the_strong_rope/features/teams/models/teams.dart';
import 'package:the_strong_rope/features/teams/providers/teams_provider.dart';
import 'package:the_strong_rope/features/teams/screens/my_teams_screen.dart';
import 'package:the_strong_rope/features/teams/screens/teams_screen.dart';

import '../teams/fake_teams_repository.dart';
import 'fake_meetings_repository.dart';

// The report of overdue meetings and who comes (issue 200, release 3 part B).

final _entries = [
  reportJson(
    id: 1,
    name: 'Alpha Desk',
    rhythm: 'weekly',
    state: 'overdue',
    overdueDays: 11,
    lastHeld: '2027-02-08',
    next: '2027-03-22',
    waiting: 1,
    reason: 'Holiday',
  ),
  reportJson(
    id: 21,
    kind: 'group',
    name: 'Delta Circle',
    rhythm: 'monthly',
    state: 'on_time',
    lastHeld: '2027-02-27',
  ),
  reportJson(
    id: 2,
    name: 'Bravo Desk',
    rhythm: 'does_not_meet',
    state: 'does_not_meet',
  ),
  reportJson(id: 3, name: 'Cedar Desk', gender: 2),
];

FakeMeetingsRepository _meetings() => FakeMeetingsRepository()
  ..entries = _entries
  ..detail = {
    'entry': _entries.first,
    'meetings': [
      {
        'date': '2027-02-22',
        'time': '11:00',
        'timezone': 'UTC',
        'state': 'cancelled',
        'reason': 'Holiday',
      },
      {
        'date': '2027-02-15',
        'time': '11:00',
        'timezone': 'UTC',
        'state': 'waiting',
        'reason': null,
      },
      {
        'date': '2027-02-08',
        'time': '11:00',
        'timezone': 'UTC',
        'state': 'held',
        'reason': null,
        'people': [
          {
            'name': 'Demo Chief',
            'mark': 'absent',
            'represented': true,
            'uninvited': false,
          },
          {
            'name': 'Demo Extra',
            'mark': null,
            'represented': false,
            'uninvited': false,
          },
          {
            'name': 'Demo Lead',
            'mark': 'present',
            'represented': false,
            'uninvited': false,
          },
          {
            'name': 'Demo Scribe',
            'mark': 'excused',
            'represented': false,
            'uninvited': false,
          },
          {
            'name': 'Demo Twin',
            'mark': 'absent',
            'represented': false,
            'uninvited': false,
          },
          {
            'name': 'Demo Visitor',
            'mark': 'present',
            'represented': false,
            'uninvited': true,
          },
        ],
      },
    ],
    'people': [
      {
        'name': 'Demo Lead',
        'present': 2,
        'of': 3,
        'represented': 1,
        'not_marked': 0,
      },
      {
        'name': 'Demo Twin',
        'present': 0,
        'of': 0,
        'represented': 0,
        'not_marked': 2,
      },
    ],
  };

Future<void> _pump(
  WidgetTester tester,
  Widget screen,
  FakeTeamsRepository teams,
  FakeMeetingsRepository meetings, {
  Size size = const Size(375, 2400),
  double textScale = 1,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final member = User(
    id: 1,
    token: 900001,
    email: 'demo@example.invalid',
    name: 'Demo Lead',
    roleId: 0,
  );
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        currentUserProvider.overrideWithValue(member),
        recentActionsMemberProvider.overrideWithValue(member.token),
        teamsRepositoryProvider.overrideWithValue(teams),
        meetingsRepositoryProvider.overrideWithValue(meetings),
      ],
      child: MaterialApp(
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(
            context,
          ).copyWith(textScaler: TextScaler.linear(textScale)),
          child: child!,
        ),
        home: screen,
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Finder _key(String key) => find.byKey(ValueKey(key));

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Future<void> _meetingsTab(WidgetTester tester) =>
    _tap(tester, find.widgetWithText(Tab, 'Meetings'));

void main() {
  testWidgets('TC-TEAM-R29-01 the overdue are first, each with its last held, '
      'next, waiting and cancelled one', (tester) async {
    await _pump(
      tester,
      const TeamsScreen(),
      FakeTeamsRepository(),
      _meetings(),
    );

    await _meetingsTab(tester);

    for (final text in [
      'Overdue',
      'Team · Gents · Weekly',
      'Overdue by 11 days',
      'Last met 8 February 2027',
      'Next: 22 March 2027',
      '1 waiting to be recorded',
      'Last one cancelled: Holiday',
      'On time',
      'Group · Gents · Monthly',
    ]) {
      expect(find.text(text), findsWidgets, reason: text);
    }
    expect(
      tester.getTopLeft(_key('report-team-1')).dy,
      lessThan(tester.getTopLeft(_key('report-group-21')).dy),
    );
  });

  testWidgets('TC-TEAM-R30-01 TC-TEAM-R68-01 what does not meet or has no '
      'rhythm is apart and not overdue', (tester) async {
    await _pump(
      tester,
      const TeamsScreen(),
      FakeTeamsRepository(),
      _meetings(),
    );

    await _meetingsTab(tester);

    expect(find.text('Other'), findsOneWidget);
    expect(find.text('Does not meet'), findsWidgets);
    expect(find.text('Not set'), findsWidgets);
    expect(find.text('No meeting recorded'), findsNWidgets(2));
    expect(
      tester.getTopLeft(find.text('Other')).dy,
      lessThan(tester.getTopLeft(_key('report-team-2')).dy),
    );
  });

  testWidgets('TC-TEAM-R31-01 a tap on one shows each share and the meetings', (
    tester,
  ) async {
    final meetings = _meetings();
    await _pump(tester, const TeamsScreen(), FakeTeamsRepository(), meetings);
    await _meetingsTab(tester);

    await _tap(tester, _key('report-team-1'));

    expect(meetings.sent, ['report of team 1']);
    for (final text in [
      'Demo Lead',
      'Present 2 of 3 · 1 by a stand-in',
      'Demo Twin',
      'No meetings to count · Not marked 2',
      '22 February 2027, 11:00',
      'Cancelled: Holiday',
      'Waiting to be recorded',
      'Held',
    ]) {
      expect(find.text(text), findsOneWidget, reason: text);
    }
  });

  for (final size in const [Size(375, 2400), Size(1200, 2000)]) {
    testWidgets('TC-TEAM-R39-02 a held meeting opens to its people by mark, '
        '${size.width} wide', (tester) async {
      await _pump(
        tester,
        const TeamsScreen(),
        FakeTeamsRepository(),
        _meetings(),
        size: size,
      );
      await _meetingsTab(tester);
      await _tap(tester, _key('report-team-1'));
      expect(find.text('Demo Visitor'), findsNothing);

      await _tap(tester, find.text('8 February 2027, 11:00'));

      // Each heading above the names under it, in this order.
      final order = [
        'Present',
        'Demo Lead',
        'Demo Visitor',
        'Represented by a stand-in',
        'Demo Chief',
        'Absent',
        'Demo Twin',
        'Excused',
        'Demo Scribe',
        'Not marked',
        'Demo Extra',
      ];
      double top(String text) => tester
          .getTopLeft(
            find.descendant(
              of: _key('meeting-people-2'),
              matching: find.text(text),
            ),
          )
          .dy;
      for (var i = 1; i < order.length; i++) {
        expect(top(order[i]), greaterThan(top(order[i - 1])), reason: order[i]);
      }
      expect(find.text('Came uninvited'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets('TC-TEAM-R20-01 the rhythm of a team and of a group is set on '
      'its page', (tester) async {
    final teams = FakeTeamsRepository();
    await _pump(tester, const TeamsScreen(), teams, _meetings());

    await _tap(tester, _key('team-1'));
    expect(find.text('Should meet: Not set'), findsOneWidget);
    await _tap(tester, _key('choose-rhythm'));
    await _tap(tester, find.widgetWithText(SimpleDialogOption, 'Weekly'));

    expect(teams.sent, ['update 1 {rhythm: weekly}']);
    expect(find.text('Should meet: Weekly'), findsOneWidget);

    await _tap(tester, find.byType(BackButton));
    await _tap(tester, find.widgetWithText(Tab, 'Groups'));
    await _tap(tester, _key('group-21'));
    await _tap(tester, _key('choose-rhythm'));
    await _tap(tester, find.widgetWithText(SimpleDialogOption, 'When needed'));

    expect(teams.sent.last, 'update group 21 {rhythm: when_needed}');
    expect(find.text('Should meet: When needed'), findsOneWidget);
  });

  testWidgets('TC-TEAM-R31-01 a coordinator and a lead open Attendance from My '
      'teams, a plain member does not', (tester) async {
    final meetings = _meetings();
    final teams = FakeTeamsRepository(
      myTeams: const [
        MyTeam(
          id: 1,
          name: 'Alpha Desk',
          gender: 1,
          position: TeamPosition.coordinator,
        ),
        MyTeam(
          id: 3,
          name: 'Cedar Desk',
          gender: 2,
          position: TeamPosition.dataAdministrator,
        ),
      ],
      myGroups: const [
        MyGroup(id: 21, name: 'Delta Circle', gender: 1, youLead: true),
        MyGroup(id: 22, name: 'Echo Circle', gender: 1),
      ],
    );
    await _pump(tester, const MyTeamsScreen(), teams, meetings);

    expect(_key('attendance-team-3'), findsNothing);
    expect(_key('attendance-group-22'), findsNothing);
    await _tap(tester, _key('attendance-group-21'));
    await _tap(tester, find.byType(BackButton));
    await _tap(tester, _key('attendance-team-1'));

    expect(meetings.sent, ['report of group 21', 'report of team 1']);
  });

  for (final size in const [Size(375, 2400), Size(1200, 900)]) {
    testWidgets('the report and one page fit at ${size.width} wide with twice '
        'the text size on a phone', (tester) async {
      await _pump(
        tester,
        const TeamsScreen(),
        FakeTeamsRepository(),
        _meetings(),
        size: size,
        textScale: size.width < 600 ? 2 : 1,
      );

      await _meetingsTab(tester);
      await _tap(tester, _key('report-team-1'));

      expect(tester.takeException(), isNull);
    });
  }
}
