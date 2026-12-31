import 'dart:async';

import 'package:the_strong_rope/features/teams/models/teams.dart';
import 'package:the_strong_rope/features/teams/repositories/teams_repository.dart';

// Invented teams and members only.

const alpha = Team(
  id: 1,
  name: 'Alpha Desk',
  gender: 1,
  hasHadMembers: true,
  members: [
    TeamMember(
      token: 900001,
      name: 'Demo Lead',
      position: TeamPosition.coordinator,
    ),
    TeamMember(token: 900002, name: 'Demo Twin', position: TeamPosition.member),
  ],
);

const bravo = Team(
  id: 2,
  name: 'Bravo Desk',
  gender: 1,
  parent: TeamRef(id: 1, name: 'Alpha Desk'),
);

const cedar = Team(id: 3, name: 'Cedar Desk', gender: 2);

/// The second account with the name of Demo Twin, in no team.
const twin = Person(
  token: 900003,
  name: 'Demo Twin',
  city: 'Pune',
  attends: ['SM2'],
  teaches: ['AYP1'],
  teams: [
    PersonTeam(
      teamId: 3,
      teamName: 'Cedar Desk',
      gender: 2,
      position: TeamPosition.dataAdministrator,
    ),
  ],
);

const inAlpha = Person(token: 900002, name: 'Demo Twin', city: 'Mumbai');

/// Holds the answers in memory and records what the screens sent.
class FakeTeamsRepository implements TeamsRepository {
  FakeTeamsRepository({
    this.genders = const [1, 2],
    this.teams = const [alpha, bravo, cedar],
    this.people = const [inAlpha, twin],
    this.record,
    this.myTeams = const [],
  });

  final List<int> genders;
  final List<Team> teams;
  List<Person> people;
  final PersonRecord? record;
  final List<MyTeam> myTeams;
  final List<String> sent = [];
  Object? refusal;
  Object? mineError;

  /// While set, a write does not answer until it is completed.
  Completer<void>? hold;

  /// By query: when an answer arrives, for the out-of-order search.
  final Map<String, Completer<List<Person>>> slowSearches = {};

  Future<void> _write(String call) async {
    sent.add(call);
    await hold?.future;
    final error = refusal;
    if (error != null) throw error;
  }

  Team _team(int id) => teams.firstWhere((t) => t.id == id);

  Team _with(Team t, {String? name, int? gender, List<TeamMember>? members}) =>
      Team(
        id: t.id,
        name: name ?? t.name,
        gender: gender ?? t.gender,
        parent: t.parent,
        hasHadMembers: t.hasHadMembers,
        members: members ?? t.members,
      );

  @override
  Future<TeamsList> list() async => TeamsList(genders: genders, teams: teams);

  @override
  Future<Team> create({
    required String name,
    required int gender,
    int? parentId,
  }) async {
    await _write('create "$name" $gender $parentId');
    return Team(id: 9, name: name, gender: gender);
  }

  @override
  Future<Team> update(int id, Map<String, Object?> changes) async {
    await _write('update $id $changes');
    return _with(
      _team(id),
      name: changes['name'] as String?,
      gender: changes['gender'] as int?,
    );
  }

  @override
  Future<void> close(int id) => _write('close $id');

  @override
  Future<List<Person>> search(String query) async {
    sent.add('search $query');
    return slowSearches[query]?.future ?? Future.value(people);
  }

  @override
  Future<PersonRecord> person(int token) async => record!;

  @override
  Future<Team> addMember(int id, int token, TeamPosition position) async {
    await _write('add $id $token ${position.wire}');
    final team = _team(id);
    return _with(
      team,
      members: [
        ...team.members,
        TeamMember(token: token, name: 'Added Demo', position: position),
      ],
    );
  }

  @override
  Future<Team> setPosition(int id, int token, TeamPosition position) async {
    await _write('position $id $token ${position.wire}');
    return _team(id);
  }

  @override
  Future<Team> removeMember(int id, int token) async {
    await _write('remove $id $token');
    final team = _team(id);
    return _with(
      team,
      members: [
        for (final m in team.members)
          if (m.token != token) m,
      ],
    );
  }

  @override
  Future<List<MyTeam>> mine() async {
    final error = mineError;
    if (error != null) throw error;
    return myTeams;
  }
}
