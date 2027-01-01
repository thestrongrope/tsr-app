import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/meetings/screens/meeting_screen.dart';
import 'package:the_strong_rope/features/teams/models/teams.dart';
import 'package:the_strong_rope/features/teams/providers/teams_provider.dart';
import 'package:the_strong_rope/features/teams/screens/my_teams_screen.dart';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../teams/fake_teams_repository.dart';
import 'fake_meetings_repository.dart';
import 'harness.dart';

const _team = MyTeam(
  id: 1,
  name: 'Alpha Desk',
  gender: 1,
  position: TeamPosition.coordinator,
  canSchedule: true,
);
const _group = MyGroup(id: 21, name: 'Delta Circle', gender: 1);

Future<FakeMeetingsRepository> _open(
  WidgetTester tester,
  FakeMeetingsRepository repository,
) async {
  await pumpMeetings(
    tester,
    ProviderScope(
      overrides: [
        myTeamsProvider.overrideWith(
          (ref) async => const MyTeams(teams: [_team], groups: [_group]),
        ),
        teamsRepositoryProvider.overrideWithValue(FakeTeamsRepository()),
      ],
      child: const MyTeamsScreen(),
    ),
    repository,
  );
  return repository;
}

void main() {
  testWidgets('TC-R69-01 coming meetings and those waiting to be recorded, '
      'and who may schedule', (tester) async {
    await _open(
      tester,
      FakeMeetingsRepository([
        meetingJson(
          id: 2,
          startsAt: '2027-06-08T14:00:00Z',
          waiting: true,
          canRecord: true,
        ),
        meetingJson(id: 3, startsAt: '2027-06-22T14:00:00Z'),
        meetingJson(
          id: 4,
          group: true,
          name: 'Delta Circle',
          startsAt: '2027-06-23T14:00:00Z',
        ),
        // Held and gone: the calendar has it.
        meetingJson(id: 5, startsAt: '2027-06-01T14:00:00Z', status: 'held'),
      ]),
    );
    expect(find.text('Waiting to be recorded'), findsOneWidget);
    expect(find.text('Coming meetings'), findsNWidgets(2));
    for (final id in [2, 3, 4]) {
      expect(key('meeting-$id'), findsOneWidget);
    }
    expect(key('meeting-5'), findsNothing);
    expect(key('schedule-team-1'), findsOneWidget);
    expect(key('schedule-group-21'), findsNothing);

    await tap(tester, key('meeting-3'));
    expect(find.byType(MeetingScreen), findsOneWidget);
  });

  testWidgets('an older server without meetings leaves My teams as it was', (
    tester,
  ) async {
    await _open(
      tester,
      FakeMeetingsRepository()
        ..listError = const ApiException('Not Found', 404),
    );
    expect(find.text('Alpha Desk'), findsOneWidget);
    expect(find.text('Coming meetings'), findsNothing);
    expect(find.textContaining('Not Found'), findsNothing);
  });

  testWidgets('any other failure says so', (tester) async {
    await _open(
      tester,
      FakeMeetingsRepository()..listError = const ApiException('Broken', 500),
    );
    expect(find.text('Retry'), findsWidgets);
  });
}
