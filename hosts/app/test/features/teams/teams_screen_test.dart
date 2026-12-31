import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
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

Future<void> _openPicker(WidgetTester tester) async {
  await _open(tester, 1);
  await _tap(tester, _key('add-member'));
}

void main() {
  testWidgets('TC-R15-01 a holder of both sides sees each team under its side '
      'with its parent, coordinators and number of members', (tester) async {
    await _pump(tester, FakeTeamsRepository());

    expect(find.text('Gents'), findsOneWidget);
    expect(find.text('Ladies'), findsOneWidget);
    expect(find.text('Under Alpha Desk'), findsOneWidget);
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

  testWidgets('the list is filtered by name', (tester) async {
    await _pump(tester, FakeTeamsRepository());

    await tester.enterText(_key('teams-filter'), 'ced');
    await tester.pumpAndSettle();

    expect(find.text('Cedar Desk'), findsOneWidget);
    expect(find.text('Alpha Desk'), findsNothing);
  });

  testWidgets('a new team is sent with its name, side and parent', (
    tester,
  ) async {
    final repository = FakeTeamsRepository();
    await _pump(tester, repository);

    await _tap(tester, _key('new-team'));
    await tester.enterText(_key('team-name'), ' Delta Desk ');
    await _tap(tester, find.widgetWithText(ChoiceChip, 'Ladies'));
    await _tap(tester, find.byType(DropdownButtonFormField<int>));
    await _tap(tester, find.text('Cedar Desk').last);
    await _tap(tester, find.text('Create'));

    expect(repository.sent, ['create "Delta Desk" 2 3']);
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
        'This ends every membership and takes the team off the lists. '
        'Its history is kept. It cannot be opened again.',
      ),
      findsOneWidget,
    );
    expect(repository.sent, isEmpty);
    await _tap(tester, find.widgetWithText(TextButton, 'Close team'));

    expect(repository.sent, ['close 1']);
    expect(find.text('Alpha Desk'), findsNothing);
    expect(find.text('Bravo Desk'), findsOneWidget);
    expect(find.text('Under Alpha Desk'), findsNothing);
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

  testWidgets('the parent choices leave out the team itself, one below it and '
      'the other side', (tester) async {
    const under = Team(
      id: 4,
      name: 'Fir Desk',
      gender: 1,
      parent: TeamRef(id: 2, name: 'Bravo Desk'),
    );
    const other = Team(id: 5, name: 'Elm Desk', gender: 1);
    final repository = FakeTeamsRepository(
      teams: const [alpha, bravo, under, other, cedar],
    );
    await _pump(tester, repository);
    await _open(tester, 2);
    await _tap(tester, _key('change-parent'));

    final choices = find.byType(SimpleDialogOption);
    Finder choice(String name) =>
        find.descendant(of: choices, matching: find.text(name));
    expect(choice('No parent team'), findsOneWidget);
    expect(choice('Alpha Desk'), findsOneWidget);
    expect(choice('Elm Desk'), findsOneWidget);
    expect(choice('Bravo Desk'), findsNothing);
    expect(choice('Fir Desk'), findsNothing);
    expect(choice('Cedar Desk'), findsNothing);

    await _tap(tester, choice('No parent team'));
    expect(repository.sent, ['update 2 {parent_id: null}']);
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
    });
  }
}
