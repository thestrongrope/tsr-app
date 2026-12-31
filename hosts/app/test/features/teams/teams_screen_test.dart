import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/features/teams/models/teams.dart';
import 'package:the_strong_rope/features/teams/providers/teams_provider.dart';
import 'package:the_strong_rope/features/teams/screens/teams_screen.dart';

import 'fake_teams_repository.dart';

// Teams (issue 200): HR's list, one team, the picker and a person.

Future<void> _pump(
  WidgetTester tester,
  FakeTeamsRepository repository, {
  Size size = const Size(800, 2000),
  double textScale = 1,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [teamsRepositoryProvider.overrideWithValue(repository)],
      child: MaterialApp(
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(
            context,
          ).copyWith(textScaler: TextScaler.linear(textScale)),
          child: child!,
        ),
        home: const TeamsScreen(),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Finder _key(String key) => find.byKey(ValueKey(key));

Future<void> _open(WidgetTester tester, int team) =>
    _tap(tester, _key('team-$team'));

/// Types a search and lets the debounce pass.
Future<void> _search(WidgetTester tester, String text) async {
  await tester.enterText(_key('person-search'), text);
  await tester.pump(const Duration(milliseconds: 500));
  await tester.pumpAndSettle();
}

Future<void> _groupsTab(WidgetTester tester) =>
    _tap(tester, find.widgetWithText(Tab, 'Groups'));

Future<void> _openGroup(WidgetTester tester) async {
  await _groupsTab(tester);
  await _tap(tester, _key('group-21'));
}

Future<void> _openPicker(WidgetTester tester) async {
  await _open(tester, 1);
  await _tap(tester, _key('add-member'));
}

void main() {
  testWidgets('TC-R15-01 a holder of both sides sees each team under its side '
      'with its coordinators and number of members', (tester) async {
    await _pump(tester, FakeTeamsRepository());

    expect(find.text('Gents'), findsOneWidget);
    expect(find.text('Ladies'), findsOneWidget);
    expect(find.text('Coordinator: Demo Lead'), findsOneWidget);
    expect(find.text('2 members'), findsOneWidget);
    expect(find.text('Cedar Desk'), findsOneWidget);

    await _open(tester, 1);
    expect(find.text('Coordinators'), findsOneWidget);
    expect(find.text('Demo Lead'), findsOneWidget);
    expect(find.text('Members'), findsOneWidget);
    expect(find.text('Demo Twin'), findsOneWidget);
  });

  testWidgets('TC-R15-01 a holder of one side sees only that side, with no '
      'side headings', (tester) async {
    await _pump(
      tester,
      FakeTeamsRepository(genders: const [2], teams: const [cedar]),
    );

    expect(find.text('Cedar Desk'), findsOneWidget);
    expect(find.text('Gents'), findsNothing);
    expect(find.text('Alpha Desk'), findsNothing);
  });

  testWidgets('the name stands out on a team card and a group card', (
    tester,
  ) async {
    await _pump(tester, FakeTeamsRepository());
    void standsOut(String name) {
      final style = tester.widget<Text>(find.text(name)).style;
      expect(style?.fontWeight, FontWeight.bold);
      expect(style?.color, AppTheme.darkText);
    }

    standsOut('Alpha Desk');
    await _groupsTab(tester);
    standsOut('Delta Circle');
  });

  testWidgets('the list is filtered by name', (tester) async {
    await _pump(tester, FakeTeamsRepository());

    await tester.enterText(_key('teams-filter'), 'ced');
    await tester.pumpAndSettle();

    expect(find.text('Cedar Desk'), findsOneWidget);
    expect(find.text('Alpha Desk'), findsNothing);
  });

  testWidgets('a new team is sent with its name and side', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);

    await _tap(tester, _key('new-team'));
    await tester.enterText(_key('team-name'), ' Delta Desk ');
    await _tap(tester, find.widgetWithText(ChoiceChip, 'Ladies'));
    await _tap(tester, find.text('Create'));

    expect(repository.sent, ['create "Delta Desk" 2']);
    expect(find.text('Delta Desk'), findsOneWidget);
  });

  testWidgets('a double tap sends one request and the buttons wait', (
    tester,
  ) async {
    final repository = FakeTeamsRepository()..hold = Completer<void>();
    await _pump(tester, repository);
    await _open(tester, 1);
    await _tap(tester, _key('member-menu-900002'));
    await _tap(tester, find.text('Remove'));
    await tester.tap(find.widgetWithText(TextButton, 'Remove'));
    await tester.tap(
      find.widgetWithText(TextButton, 'Remove'),
      warnIfMissed: false,
    );
    await tester.pumpAndSettle();

    expect(repository.sent, ['remove 1 900002']);
    for (final key in ['add-member', 'rename-team', 'close-team']) {
      expect(
        tester.widget<ButtonStyleButton>(_key(key)).onPressed,
        isNull,
        reason: key,
      );
    }
    repository.hold!.complete();
    await tester.pumpAndSettle();
    expect(_key('member-900002'), findsNothing);
    expect(
      tester.widget<ButtonStyleButton>(_key('add-member')).onPressed,
      isNotNull,
    );
  });

  testWidgets('removing asks first and Back sends nothing', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _open(tester, 1);
    await _tap(tester, _key('member-menu-900002'));
    await _tap(tester, find.text('Remove'));

    expect(find.text('Remove Demo Twin?'), findsOneWidget);
    expect(find.textContaining('Alpha Desk ends now'), findsOneWidget);
    await _tap(tester, find.text('Back'));

    expect(repository.sent, isEmpty);
  });

  testWidgets('closing asks first, says what will happen, and takes the team '
      'off the list', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _open(tester, 1);
    await _tap(tester, _key('close-team'));

    expect(
      find.text(
        'This ends every membership and takes the team off the lists and out '
        'of its groups. Its history is kept. It cannot be opened again.',
      ),
      findsOneWidget,
    );
    expect(repository.sent, isEmpty);
    await _tap(tester, find.widgetWithText(TextButton, 'Close team'));

    expect(repository.sent, ['close 1']);
    expect(find.text('Alpha Desk'), findsNothing);
    expect(find.text('Bravo Desk'), findsOneWidget);
  });

  testWidgets("the server's reason is shown when it refuses", (tester) async {
    final repository = FakeTeamsRepository()
      ..refusal = const ApiException('This team is closed', 409);
    await _pump(tester, repository);
    await _open(tester, 1);
    await _tap(tester, _key('rename-team'));
    await tester.enterText(_key('team-name'), 'Echo Desk');
    await _tap(tester, find.text('Save'));

    expect(find.text('This team is closed'), findsOneWidget);
    expect(find.text('Echo Desk'), findsNothing);
  });

  testWidgets('a rename and a change of position are sent', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _open(tester, 1);

    await _tap(tester, _key('member-menu-900002'));
    await _tap(tester, find.text('Change position'));
    await _tap(tester, find.text('Data administrator'));
    await _tap(tester, _key('rename-team'));
    await tester.enterText(_key('team-name'), 'Echo Desk');
    await _tap(tester, find.text('Save'));

    expect(repository.sent, [
      'position 1 900002 data_administrator',
      'update 1 {name: Echo Desk}',
    ]);
    expect(find.text('Echo Desk'), findsOneWidget);
  });

  testWidgets('the side changes only while the team has had no member', (
    tester,
  ) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _open(tester, 1);
    expect(_key('change-side'), findsNothing);
    expect(
      find.text('The side cannot change once the team has had members.'),
      findsOneWidget,
    );
    await tester.pageBack();
    await tester.pumpAndSettle();

    await _open(tester, 3);
    await _tap(tester, _key('change-side'));
    await _tap(tester, find.widgetWithText(TextButton, 'Move to Gents'));
    expect(repository.sent, ['update 3 {gender: 1}']);
  });

  testWidgets('TC-R16-01 the picker tells two accounts of one name apart and '
      'marks who is already in the team', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _openPicker(tester);
    await _search(tester, 'demo twin');

    Finder inRow(int token, String text) =>
        find.descendant(of: _key('person-$token'), matching: find.text(text));
    expect(inRow(900003, 'Member number 900003'), findsOneWidget);
    expect(inRow(900003, 'Pune'), findsOneWidget);
    expect(inRow(900003, 'Attends: SM2'), findsOneWidget);
    expect(inRow(900003, 'Teaches: AYP1'), findsOneWidget);
    expect(inRow(900003, 'Cedar Desk: Data administrator'), findsOneWidget);
    expect(inRow(900002, 'Member number 900002'), findsOneWidget);
    expect(inRow(900002, 'Already in this team'), findsOneWidget);

    await _tap(tester, _key('person-900002'));
    expect(find.byType(SimpleDialog), findsNothing);

    await _tap(tester, _key('person-900003'));
    await _tap(tester, find.text('Coordinator'));
    expect(repository.sent, ['search demo twin', 'add 1 900003 coordinator']);
    expect(_key('member-900003'), findsOneWidget);
  });

  testWidgets('the search waits for typing to stop, asks nothing under two '
      'characters and ignores a late answer', (tester) async {
    final repository = FakeTeamsRepository();
    final first = Completer<List<Person>>();
    repository.slowSearches['de'] = first;
    await _pump(tester, repository);
    await _openPicker(tester);

    await _search(tester, ' d ');
    expect(repository.sent, isEmpty);

    await tester.enterText(_key('person-search'), 'd');
    await tester.pump(const Duration(milliseconds: 100));
    await tester.enterText(_key('person-search'), 'de');
    await tester.pump(const Duration(milliseconds: 500));
    repository.people = const [twin];
    await _search(tester, 'demo');
    first.complete(const [inAlpha]);
    await tester.pumpAndSettle();

    expect(repository.sent, ['search de', 'search demo']);
    expect(_key('person-900003'), findsOneWidget);
    expect(_key('person-900002'), findsNothing);
  });

  testWidgets('TC-R19-01 a person opens with their present and past teams and '
      'dates', (tester) async {
    final repository = FakeTeamsRepository(
      record: const PersonRecord(
        person: twin,
        history: [
          Membership(
            teamId: 1,
            teamName: 'Alpha Desk',
            gender: 1,
            position: TeamPosition.member,
            addedAt: '2026-03-04T12:00:00Z',
          ),
          Membership(
            teamId: 8,
            teamName: 'Old Desk',
            gender: 1,
            position: TeamPosition.coordinator,
            addedAt: '2026-01-03T12:00:00Z',
            endedAt: '2026-02-05T12:00:00Z',
            teamClosed: true,
          ),
        ],
      ),
    );
    await _pump(tester, repository);
    await _open(tester, 1);
    await _tap(tester, _key('member-900002'));

    expect(find.text('Teams now'), findsOneWidget);
    expect(find.text('Past teams'), findsOneWidget);
    expect(find.text('Since 4 Mar 2026'), findsOneWidget);
    expect(find.text('3 Jan 2026 to 5 Feb 2026'), findsOneWidget);
    expect(find.text('Team closed'), findsOneWidget);
    expect(find.text('Member number 900003'), findsOneWidget);
  });

  testWidgets('TC-R41-01 a group is made from the teams chosen on its side', (
    tester,
  ) async {
    final repository = FakeTeamsRepository(groups: const []);
    await _pump(tester, repository);
    await _groupsTab(tester);
    expect(find.text('No groups yet.'), findsOneWidget);

    await _tap(tester, _key('new-group'));
    await tester.enterText(_key('team-name'), ' Echo Circle ');
    await tester.pumpAndSettle();
    expect(_key('pick-team-3'), findsNothing, reason: 'a ladies team');
    await _tap(tester, _key('pick-team-1'));
    await tester.enterText(_key('pick-filter'), 'bra');
    await tester.pumpAndSettle();
    expect(_key('pick-team-1'), findsNothing);
    await _tap(tester, _key('pick-team-2'));
    await _tap(tester, _key('group-form-save'));

    expect(repository.sent, ['group "Echo Circle" 1 [1, 2]']);
    expect(find.text('Echo Circle'), findsOneWidget);
  });

  testWidgets('TC-R41-01 an answer without groups lists none', (tester) async {
    final list = TeamsList.fromJson(const {
      'genders': [1],
      'teams': [],
    });

    expect(list.groups, isEmpty);
  });

  testWidgets('a group shows a stand-in as for their coordinator, and names '
      'and removes no one', (tester) async {
    await _pump(tester, FakeTeamsRepository());
    await _openGroup(tester);

    expect(find.text('Coordinator of Alpha Desk'), findsOneWidget);
    expect(find.text('Demo Twin, for Demo Lead'), findsOneWidget);
    expect(find.text('Add a person'), findsNothing);
    expect(find.byTooltip('Remove'), findsNothing);
  });

  const duo = Team(
    id: 6,
    name: 'Duo Desk',
    gender: 1,
    hasHadMembers: true,
    members: [
      TeamMember(
        token: 900005,
        name: 'Demo Chief',
        position: TeamPosition.coordinator,
      ),
      TeamMember(
        token: 900001,
        name: 'Demo Lead',
        position: TeamPosition.coordinator,
      ),
      TeamMember(
        token: 900002,
        name: 'Demo Twin',
        position: TeamPosition.member,
      ),
      TeamMember(
        token: 900006,
        name: 'Demo Scribe',
        position: TeamPosition.dataAdministrator,
      ),
    ],
  );

  Finder option(String name) => find.descendant(
    of: find.byType(SimpleDialogOption),
    matching: find.text(name),
  );

  testWidgets("TC-R50-01 HR chooses, changes and removes a coordinator's "
      'stand-in from the members who are not coordinators', (tester) async {
    final repository = FakeTeamsRepository(teams: const [duo]);
    await _pump(tester, repository);
    await _open(tester, 6);
    Finder under(int token, String text) =>
        find.descendant(of: _key('member-$token'), matching: find.text(text));

    await _tap(tester, _key('member-menu-900001'));
    await _tap(tester, find.text('Choose stand-in'));
    expect(option('Demo Twin'), findsOneWidget);
    expect(option('Demo Scribe'), findsOneWidget);
    expect(option('Demo Chief'), findsNothing);
    expect(option('Demo Lead'), findsNothing);
    await _tap(tester, option('Demo Twin'));
    expect(under(900001, 'Stand-in: Demo Twin'), findsOneWidget);
    expect(find.textContaining('Stand-in:'), findsOneWidget);

    await _tap(tester, _key('member-menu-900001'));
    await _tap(tester, find.text('Change stand-in'));
    await _tap(tester, option('Demo Scribe'));
    expect(under(900001, 'Stand-in: Demo Scribe'), findsOneWidget);

    await _tap(tester, _key('member-menu-900001'));
    await _tap(tester, find.text('Remove stand-in'));
    await _tap(tester, find.widgetWithText(TextButton, 'Remove stand-in'));
    expect(find.textContaining('Stand-in:'), findsNothing);

    await _tap(tester, _key('member-menu-900002'));
    expect(find.text('Choose stand-in'), findsNothing);
    expect(repository.sent, [
      'stand-in 6 900001 900002',
      'stand-in 6 900001 900006',
      'no stand-in 6 900001',
    ]);
  });

  testWidgets('with only coordinators, HR is told to add a member first', (
    tester,
  ) async {
    const alone = Team(
      id: 7,
      name: 'Solo Desk',
      gender: 1,
      members: [
        TeamMember(
          token: 900005,
          name: 'Demo Chief',
          position: TeamPosition.coordinator,
        ),
      ],
    );
    final repository = FakeTeamsRepository(teams: const [alone]);
    await _pump(tester, repository);
    await _open(tester, 7);
    await _tap(tester, _key('member-menu-900005'));
    await _tap(tester, find.text('Choose stand-in'));

    expect(find.text('Add a member first.'), findsOneWidget);
    expect(repository.sent, isEmpty);
  });

  testWidgets("the server's reason is shown when it refuses a stand-in", (
    tester,
  ) async {
    final repository = FakeTeamsRepository(teams: const [duo])
      ..refusal = const ApiException('This team is closed', 409);
    await _pump(tester, repository);
    await _open(tester, 6);
    await _tap(tester, _key('member-menu-900001'));
    await _tap(tester, find.text('Choose stand-in'));
    await _tap(tester, option('Demo Twin'));

    expect(find.text('This team is closed'), findsOneWidget);
    expect(find.textContaining('Stand-in:'), findsNothing);
  });

  testWidgets('a rename and a new set of teams of a group are sent', (
    tester,
  ) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _openGroup(tester);

    await _tap(tester, _key('rename-group'));
    await tester.enterText(_key('team-name'), 'Echo Circle');
    await _tap(tester, find.text('Save'));
    await _tap(tester, _key('choose-teams'));
    await _tap(tester, _key('pick-team-2'));
    await _tap(tester, _key('group-form-save'));

    expect(repository.sent, [
      'update group 21 {name: Echo Circle}',
      'update group 21 {team_ids: [1]}',
    ]);
    expect(find.text('Echo Circle'), findsOneWidget);
  });

  testWidgets('closing a group asks first, says its teams stay, and takes it '
      'off the list', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _openGroup(tester);
    await _tap(tester, _key('close-group'));

    expect(
      find.text(
        'The group is taken off the lists; its teams stay as they are. '
        'Its history is kept. It cannot be opened again.',
      ),
      findsOneWidget,
    );
    expect(repository.sent, isEmpty);
    await _tap(tester, find.widgetWithText(TextButton, 'Close group'));

    expect(repository.sent, ['close group 21']);
    expect(find.text('Delta Circle'), findsNothing);
  });

  testWidgets("the server's reason is shown when it refuses a group", (
    tester,
  ) async {
    final repository = FakeTeamsRepository()
      ..refusal = const ApiException('This group is closed', 409);
    await _pump(tester, repository);
    await _openGroup(tester);
    await _tap(tester, _key('rename-group'));
    await tester.enterText(_key('team-name'), 'Echo Circle');
    await _tap(tester, find.text('Save'));

    expect(find.text('This group is closed'), findsOneWidget);
    expect(find.text('Echo Circle'), findsNothing);
  });

  testWidgets('TC-R49-01 a lead is chosen, shown first with a mark, changed '
      'and removed', (tester) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);
    await _openGroup(tester);
    Finder mark(int token) => find.descendant(
      of: _key('group-person-$token'),
      matching: find.text('Lead'),
    );
    expect(find.text('Lead'), findsNothing);
    expect(_key('remove-lead'), findsNothing);

    await _tap(tester, find.text('Choose lead'));
    await _search(tester, 'demo twin');
    await _tap(tester, _key('person-900003'));
    expect(mark(900003), findsOneWidget);
    expect(
      tester.getTopLeft(_key('group-person-900003')).dy,
      lessThan(tester.getTopLeft(_key('group-person-900001')).dy),
    );

    await _tap(tester, find.text('Change lead'));
    await _search(tester, 'demo');
    expect(find.text('Already the lead'), findsOneWidget);
    await _tap(tester, _key('person-900002'));

    await _tap(tester, _key('remove-lead'));
    expect(find.text('Remove the lead?'), findsOneWidget);
    await _tap(tester, find.widgetWithText(TextButton, 'Remove lead'));

    expect(repository.sent.where((s) => s.startsWith('update')), [
      'update group 21 {lead_token: 900003}',
      'update group 21 {lead_token: 900002}',
      'update group 21 {lead_token: null}',
    ]);
    expect(find.text('Lead'), findsNothing);
  });

  testWidgets('a double tap on a group sends one request', (tester) async {
    final repository = FakeTeamsRepository()..hold = Completer<void>();
    await _pump(tester, repository);
    await _openGroup(tester);
    await _tap(tester, _key('choose-lead'));
    await _search(tester, 'demo twin');
    await tester.tap(_key('person-900003'));
    await tester.tap(_key('person-900003'), warnIfMissed: false);
    await tester.pumpAndSettle();

    expect(repository.sent, [
      'search demo twin',
      'update group 21 {lead_token: 900003}',
    ]);
    for (final key in [
      'choose-lead',
      'rename-group',
      'choose-teams',
      'close-group',
    ]) {
      expect(
        tester.widget<ButtonStyleButton>(_key(key)).onPressed,
        isNull,
        reason: key,
      );
    }
    repository.hold!.complete();
    await tester.pumpAndSettle();
  });

  testWidgets("a team's page lists the groups it is in", (tester) async {
    await _pump(tester, FakeTeamsRepository());
    await _open(tester, 1);

    expect(find.text('In groups'), findsOneWidget);
    expect(find.text('Delta Circle'), findsOneWidget);
    await tester.pageBack();
    await tester.pumpAndSettle();
    await _open(tester, 3);
    expect(find.text('In groups'), findsNothing);
  });

  testWidgets('the groups are fresh after a coordinator changes', (
    tester,
  ) async {
    final repository = FakeTeamsRepository()
      ..groupsAfterTeamWrite = const [
        TeamGroup(
          id: 21,
          name: 'Delta Circle',
          gender: 1,
          teams: [(id: 1, name: 'Alpha Desk')],
          people: [
            GroupPerson(token: 900002, name: 'Demo Twin', coordinates: [1]),
          ],
        ),
      ];
    await _pump(tester, repository);
    await _open(tester, 1);
    await _tap(tester, _key('member-menu-900002'));
    await _tap(tester, find.text('Change position'));
    await _tap(tester, find.text('Coordinator'));
    await tester.pageBack();
    await tester.pumpAndSettle();
    await _groupsTab(tester);
    await _tap(tester, _key('group-21'));

    expect(_key('group-person-900002'), findsOneWidget);
    expect(_key('group-person-900001'), findsNothing);
  });

  for (final (size, scale) in const [
    (Size(360, 800), 1.0),
    (Size(360, 800), 2.0),
    (Size(1200, 900), 1.0),
  ]) {
    testWidgets('the screens fit ${size.width.round()} wide at text size '
        '$scale', (tester) async {
      await _pump(tester, FakeTeamsRepository(), size: size, textScale: scale);
      expect(tester.takeException(), isNull);
      await _openPicker(tester);
      await _search(tester, 'demo');
      expect(tester.takeException(), isNull);
      await _tap(tester, _key('person-900003'));
      await _tap(tester, find.text('Member').last);
      expect(tester.takeException(), isNull);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await _groupsTab(tester);
      await _tap(tester, _key('group-21'));
      expect(tester.takeException(), isNull);
      await _tap(tester, _key('choose-teams'));
      expect(tester.takeException(), isNull);
    });
  }
}
