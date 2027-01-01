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

const bravo = Team(id: 2, name: 'Bravo Desk', gender: 1);

const cedar = Team(id: 3, name: 'Cedar Desk', gender: 2);

/// A group of the two gents teams: Demo Lead coordinates one of them, Demo
/// Twin stands in for them.
const delta = TeamGroup(
  id: 21,
  name: 'Delta Circle',
  gender: 1,
  teams: [(id: 1, name: 'Alpha Desk'), (id: 2, name: 'Bravo Desk')],
  people: [
    GroupPerson(token: 900001, name: 'Demo Lead', coordinates: [1]),
    GroupPerson(
      token: 900002,
      name: 'Demo Twin',
      standsIn: [(teamId: 1, coordinator: 'Demo Lead')],
    ),
  ],
);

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
    this.groups = const [delta],
    this.people = const [inAlpha, twin],
    this.record,
    this.myTeams = const [],
    this.myGroups = const [],
  });

  final List<int> genders;

  /// As the server keeps them: a write changes what is listed next.
  List<Team> teams;
  List<TeamGroup> groups;

  /// What the groups are once a team has been written: their people follow.
  List<TeamGroup>? groupsAfterTeamWrite;
  List<Person> people;
  final PersonRecord? record;
  List<MyTeam> myTeams;
  final List<MyGroup> myGroups;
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

  void _teamWritten() => groups = groupsAfterTeamWrite ?? groups;

  Team _save(Team team) {
    teams = [for (final t in teams) t.id == team.id ? team : t];
    return team;
  }

  TeamGroup _saveGroup(TeamGroup group) {
    groups = [for (final g in groups) g.id == group.id ? group : g];
    return group;
  }

  Team _with(
    Team t, {
    String? name,
    int? gender,
    List<TeamMember>? members,
    Rhythm? rhythm,
  }) => Team(
    id: t.id,
    name: name ?? t.name,
    gender: gender ?? t.gender,
    hasHadMembers: t.hasHadMembers,
    members: members ?? t.members,
    rhythm: rhythm ?? t.rhythm,
  );

  @override
  Future<TeamsList> list() async =>
      TeamsList(genders: genders, teams: teams, groups: groups);

  @override
  Future<Team> create({required String name, required int gender}) async {
    await _write('create "$name" $gender');
    return Team(id: 9, name: name, gender: gender);
  }

  @override
  Future<Team> update(int id, Map<String, Object?> changes) async {
    await _write('update $id $changes');
    return _save(
      _with(
        _team(id),
        name: changes['name'] as String?,
        gender: changes['gender'] as int?,
        rhythm: Rhythm.fromWire(changes['rhythm']),
      ),
    );
  }

  @override
  Future<void> close(int id) async {
    await _write('close $id');
    teams = [
      for (final t in teams)
        if (t.id != id) t,
    ];
    _teamWritten();
  }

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
    return _save(
      _with(
        team,
        members: [
          ...team.members,
          TeamMember(token: token, name: 'Added Demo', position: position),
        ],
      ),
    );
  }

  @override
  Future<Team> setPosition(int id, int token, TeamPosition position) async {
    await _write('position $id $token ${position.wire}');
    _teamWritten();
    return _team(id);
  }

  @override
  Future<Team> removeMember(int id, int token) async {
    await _write('remove $id $token');
    final team = _team(id);
    return _save(
      _with(
        team,
        members: [
          for (final m in team.members)
            if (m.token != token) m,
        ],
      ),
    );
  }

  @override
  Future<Team> setStandIn(int id, int coordinator, int token) async {
    await _write('stand-in $id $coordinator $token');
    final team = _team(id);
    final name = team.members.firstWhere((m) => m.token == token).name;
    return _save(_withStandIn(team, coordinator, (token: token, name: name)));
  }

  @override
  Future<Team> removeStandIn(int id, int coordinator) async {
    await _write('no stand-in $id $coordinator');
    return _save(_withStandIn(_team(id), coordinator, null));
  }

  Team _withStandIn(
    Team team,
    int coordinator,
    ({int token, String name})? standIn,
  ) => _with(
    team,
    members: [
      for (final m in team.members)
        m.token == coordinator
            ? TeamMember(
                token: m.token,
                name: m.name,
                position: m.position,
                standIn: standIn,
              )
            : m,
    ],
  );

  @override
  Future<void> chooseMyStandIn(int id, int memberId) async {
    await _write('my stand-in $id $memberId');
    _setMine(
      id,
      (t) => t.others.firstWhere((o) => o.memberId == memberId).name,
    );
  }

  @override
  Future<void> removeMyStandIn(int id) async {
    await _write('no stand-in of mine $id');
    _setMine(id, (t) => null);
  }

  void _setMine(int id, String? Function(MyTeam) standIn) {
    myTeams = [
      for (final t in myTeams)
        t.id == id
            ? MyTeam(
                id: t.id,
                name: t.name,
                gender: t.gender,
                position: t.position,
                others: t.others,
                myStandIn: standIn(t),
                youStandInFor: t.youStandInFor,
              )
            : t,
    ];
  }

  @override
  Future<MyTeams> mine() async {
    final error = mineError;
    if (error != null) throw error;
    return MyTeams(teams: myTeams, groups: myGroups);
  }

  TeamGroup _groupNamed(int id) => groups.firstWhere((g) => g.id == id);

  TeamGroup _answer(
    TeamGroup g, {
    String? name,
    List<GroupPerson>? people,
    Rhythm? rhythm,
  }) => TeamGroup(
    id: g.id,
    name: name ?? g.name,
    gender: g.gender,
    teams: g.teams,
    people: people ?? g.people,
    rhythm: rhythm ?? g.rhythm,
  );

  @override
  Future<TeamGroup> createGroup({
    required String name,
    required int gender,
    required List<int> teamIds,
  }) async {
    await _write('group "$name" $gender $teamIds');
    return TeamGroup(id: 29, name: name, gender: gender);
  }

  /// The lead first, as the server answers; someone who is only the lead is
  /// among the people while they are.
  TeamGroup _withLead(TeamGroup group, int? token) {
    final people = [
      for (final p in group.people)
        if (p.coordinates.isNotEmpty ||
            p.standsIn.isNotEmpty ||
            p.token == token)
          GroupPerson(
            token: p.token,
            name: p.name,
            standsIn: p.standsIn,
            coordinates: p.coordinates,
            lead: p.token == token,
          ),
      if (token != null && group.people.every((p) => p.token != token))
        GroupPerson(token: token, name: 'Demo Twin', lead: true),
    ];
    return _answer(
      group,
      people: [...people]
        ..sort((a, b) => a.lead == b.lead ? 0 : (a.lead ? -1 : 1)),
    );
  }

  @override
  Future<TeamGroup> updateGroup(int id, Map<String, Object?> changes) async {
    await _write('update group $id $changes');
    if (changes.containsKey('lead_token')) {
      return _saveGroup(
        _withLead(_groupNamed(id), changes['lead_token'] as int?),
      );
    }
    return _saveGroup(
      _answer(
        _groupNamed(id),
        name: changes['name'] as String?,
        rhythm: Rhythm.fromWire(changes['rhythm']),
      ),
    );
  }

  @override
  Future<void> closeGroup(int id) => _write('close group $id');
}
