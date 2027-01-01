import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/meetings/providers/meetings_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';
import 'package:the_strong_rope/features/profile/presentation/me_screen.dart';
import 'package:the_strong_rope/features/teams/models/teams.dart';
import 'package:the_strong_rope/features/teams/providers/teams_provider.dart';
import 'package:the_strong_rope/features/teams/screens/my_teams_screen.dart';

import '../meetings/fake_meetings_repository.dart';
import 'fake_teams_repository.dart';

// A member's own teams (issue 200): the tile on Me and its screen.

final _member = User(
  id: 1,
  token: 900001,
  email: 'demo@example.invalid',
  name: 'Demo Lead',
  roleId: 0,
);

const _mine = [
  MyTeam(
    id: 1,
    name: 'Alpha Desk',
    gender: 1,
    position: TeamPosition.coordinator,
    others: [
      (name: 'Demo Twin', position: TeamPosition.member, memberId: 71),
      (name: 'Demo Scribe', position: TeamPosition.member, memberId: 72),
      (name: 'Demo Chief', position: TeamPosition.coordinator, memberId: 73),
    ],
  ),
  MyTeam(
    id: 3,
    name: 'Cedar Desk',
    gender: 2,
    position: TeamPosition.dataAdministrator,
    youStandInFor: ['Demo Chief'],
  ),
];

const _groups = [
  MyGroup(
    id: 21,
    name: 'Delta Circle',
    gender: 1,
    teams: ['Alpha Desk', 'Bravo Desk'],
    others: [
      (name: 'Demo Extra', lead: true, standsInFor: []),
      (name: 'Demo Deputy', lead: false, standsInFor: ['Demo Chief']),
    ],
  ),
  MyGroup(id: 22, name: 'Echo Circle', gender: 1, youLead: true),
];

Future<void> _pump(
  WidgetTester tester,
  Widget screen,
  FakeTeamsRepository repository, {
  Size size = const Size(800, 2000),
  double textScale = 1,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        currentUserProvider.overrideWithValue(_member),
        recentActionsMemberProvider.overrideWithValue(_member.token),
        meetingsRepositoryProvider.overrideWithValue(FakeMeetingsRepository()),
        unreadNotificationCountProvider.overrideWithValue(0),
        teamsRepositoryProvider.overrideWithValue(repository),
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

void main() {
  testWidgets('TC-R14-01 both teams show with my position and the others, and '
      'no member number', (tester) async {
    await _pump(
      tester,
      const MyTeamsScreen(),
      FakeTeamsRepository(myTeams: _mine),
    );

    expect(find.text('Alpha Desk'), findsOneWidget);
    expect(find.text('Gents · You are: Coordinator'), findsOneWidget);
    expect(find.text('Demo Twin'), findsOneWidget);
    expect(find.text('Member'), findsNWidgets(2));
    expect(find.text('Cedar Desk'), findsOneWidget);
    expect(find.text('Ladies · You are: Data administrator'), findsOneWidget);
    expect(find.text('No one else is in this team yet.'), findsOneWidget);
    expect(find.textContaining('900'), findsNothing);
  });

  testWidgets('the name stands out on a team card and a group card', (
    tester,
  ) async {
    await _pump(
      tester,
      const MyTeamsScreen(),
      FakeTeamsRepository(myTeams: _mine, myGroups: _groups),
    );

    for (final name in ['Alpha Desk', 'Delta Circle']) {
      final style = tester.widget<Text>(find.text(name)).style;
      expect(style?.fontWeight, FontWeight.bold);
      expect(style?.color, AppTheme.darkText);
    }
  });

  testWidgets('TC-R47-01 a group shows with its teams and the others, and no '
      'member number', (tester) async {
    await _pump(
      tester,
      const MyTeamsScreen(),
      FakeTeamsRepository(myGroups: _groups),
    );

    expect(find.text('Groups'), findsOneWidget);
    expect(find.text('Delta Circle'), findsOneWidget);
    expect(find.text('Teams: Alpha Desk, Bravo Desk'), findsOneWidget);
    expect(find.text('Demo Extra'), findsOneWidget);
    expect(find.text('Demo Deputy, for Demo Chief'), findsOneWidget);
    expect(find.textContaining('900'), findsNothing);
  });

  testWidgets('TC-R49-01 the lead is marked, and I am told when I lead', (
    tester,
  ) async {
    await _pump(
      tester,
      const MyTeamsScreen(),
      FakeTeamsRepository(myGroups: _groups),
    );

    expect(find.text('Lead'), findsOneWidget);
    expect(find.text('You lead this group'), findsOneWidget);
  });

  Finder option(String name) => find.descendant(
    of: find.byType(SimpleDialogOption),
    matching: find.text(name),
  );
  Finder key(String name) => find.byKey(ValueKey(name));
  Future<void> tap(WidgetTester tester, Finder finder) async {
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  testWidgets('TC-R50-01 I choose, change and remove my own stand-in where I '
      'coordinate', (tester) async {
    final repository = FakeTeamsRepository(myTeams: _mine);
    await _pump(tester, const MyTeamsScreen(), repository);
    expect(find.text('No stand-in'), findsOneWidget);
    expect(key('choose-stand-in-3'), findsNothing);
    expect(key('remove-stand-in-1'), findsNothing);
    expect(find.text('You stand in for Demo Chief'), findsOneWidget);

    await tap(tester, key('choose-stand-in-1'));
    expect(option('Demo Twin'), findsOneWidget);
    expect(option('Demo Chief'), findsNothing);
    await tap(tester, option('Demo Twin'));
    expect(find.text('Your stand-in: Demo Twin'), findsOneWidget);

    await tap(tester, find.text('Change stand-in'));
    await tap(tester, option('Demo Scribe'));
    expect(find.text('Your stand-in: Demo Scribe'), findsOneWidget);

    await tap(tester, key('remove-stand-in-1'));
    await tap(tester, find.widgetWithText(TextButton, 'Remove stand-in'));
    expect(find.text('No stand-in'), findsOneWidget);
    expect(repository.sent, [
      'my stand-in 1 71',
      'my stand-in 1 72',
      'no stand-in of mine 1',
    ]);
  });

  testWidgets('with no member to choose, I am told to add one first', (
    tester,
  ) async {
    const alone = MyTeam(
      id: 1,
      name: 'Alpha Desk',
      gender: 1,
      position: TeamPosition.coordinator,
    );
    await _pump(
      tester,
      const MyTeamsScreen(),
      FakeTeamsRepository(myTeams: const [alone]),
    );
    await tap(tester, key('choose-stand-in-1'));

    expect(find.text('Add a member first.'), findsOneWidget);
  });

  testWidgets('my stand-in: the refusal is shown, and a double tap sends one '
      'request', (tester) async {
    final repository = FakeTeamsRepository(myTeams: _mine)
      ..hold = Completer<void>()
      ..refusal = const ApiException(
        'Only a coordinator of the team can choose a stand-in.',
        403,
      );
    await _pump(tester, const MyTeamsScreen(), repository);
    await tap(tester, key('choose-stand-in-1'));
    await tester.tap(option('Demo Twin'));
    await tester.tap(option('Demo Twin'), warnIfMissed: false);
    await tester.pumpAndSettle();

    expect(repository.sent, ['my stand-in 1 71']);
    expect(
      tester.widget<ButtonStyleButton>(key('choose-stand-in-1')).onPressed,
      isNull,
    );
    repository.hold!.complete();
    await tester.pumpAndSettle();
    expect(
      find.text('Only a coordinator of the team can choose a stand-in.'),
      findsOneWidget,
    );
    expect(find.text('No stand-in'), findsOneWidget);
  });

  test('an answer without stand-ins is read as none', () {
    final mine = MyTeams.fromJson(const {
      'teams': [
        {
          'id': 1,
          'name': 'Alpha Desk',
          'gender': 1,
          'position': 'member',
          'members': <Object>[],
        },
      ],
    });

    expect(mine.teams.single.myStandIn, isNull);
    expect(mine.teams.single.youStandInFor, isEmpty);
  });

  testWidgets('the My teams tile shows for a member with only a group', (
    tester,
  ) async {
    await _pump(
      tester,
      const MeScreen(),
      FakeTeamsRepository(myGroups: _groups),
    );

    expect(find.byKey(const ValueKey('my-teams')), findsOneWidget);
  });

  test('an answer without groups is read as none', () {
    final mine = MyTeams.fromJson(const {'teams': []});

    expect(mine.groups, isEmpty);
    expect(mine.isEmpty, isTrue);
  });

  testWidgets('the My teams tile shows for a member in a team', (tester) async {
    await _pump(tester, const MeScreen(), FakeTeamsRepository(myTeams: _mine));

    expect(find.byKey(const ValueKey('my-teams')), findsOneWidget);
  });

  testWidgets('no My teams tile for a member in no team', (tester) async {
    await _pump(tester, const MeScreen(), FakeTeamsRepository());

    expect(find.byKey(const ValueKey('my-teams')), findsNothing);
    expect(find.text('Profile'), findsOneWidget);
  });

  testWidgets('an older server shows no tile and no error', (tester) async {
    await _pump(
      tester,
      const MeScreen(),
      FakeTeamsRepository()..mineError = const ApiException('Not Found', 404),
    );

    expect(find.byKey(const ValueKey('my-teams')), findsNothing);
    expect(find.text('Not Found'), findsNothing);
  });

  for (final (size, scale) in const [
    (Size(360, 800), 2.0),
    (Size(1200, 900), 1.0),
  ]) {
    testWidgets(
      'My teams fits ${size.width.round()} wide at text size $scale',
      (tester) async {
        await _pump(
          tester,
          const MyTeamsScreen(),
          FakeTeamsRepository(myTeams: _mine),
          size: size,
          textScale: scale,
        );

        expect(tester.takeException(), isNull);
        expect(find.text('Alpha Desk'), findsOneWidget);
      },
    );
  }
}
