import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';
import 'package:the_strong_rope/features/profile/presentation/me_screen.dart';
import 'package:the_strong_rope/features/teams/models/teams.dart';
import 'package:the_strong_rope/features/teams/providers/teams_provider.dart';
import 'package:the_strong_rope/features/teams/screens/my_teams_screen.dart';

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
    others: [(name: 'Demo Twin', position: TeamPosition.member)],
  ),
  MyTeam(
    id: 3,
    name: 'Cedar Desk',
    gender: 2,
    position: TeamPosition.dataAdministrator,
  ),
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
    expect(find.text('Member'), findsOneWidget);
    expect(find.text('Cedar Desk'), findsOneWidget);
    expect(find.text('Ladies · You are: Data administrator'), findsOneWidget);
    expect(find.text('No one else is in this team yet.'), findsOneWidget);
    expect(find.textContaining('900'), findsNothing);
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
