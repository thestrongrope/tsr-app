/// The answers of the team routes (issue 200): `/admin/teams` for HR and
/// `/me/teams` for a member.
library;

enum TeamPosition {
  coordinator('coordinator', 'Coordinator', 'Coordinators'),
  dataAdministrator(
    'data_administrator',
    'Data administrator',
    'Data administrators',
  ),
  member('member', 'Member', 'Members');

  const TeamPosition(this.wire, this.label, this.plural);

  final String wire;
  final String label;
  final String plural;

  static TeamPosition fromWire(Object? value) =>
      values.firstWhere((p) => p.wire == value);
}

/// Gender 1 is gents, 2 is ladies.
String sideLabel(int gender) => gender == 1 ? 'Gents' : 'Ladies';

typedef Json = Map<String, dynamic>;

List<T> _list<T>(Object? value, T Function(Json) read) => [
  for (final item in value as List) read(item as Json),
];

class TeamRef {
  const TeamRef({required this.id, required this.name});

  final int id;
  final String name;
}

class TeamMember {
  const TeamMember({
    required this.token,
    required this.name,
    required this.position,
  });

  factory TeamMember.fromJson(Json json) => TeamMember(
    token: json['token'] as int,
    name: json['name'] as String,
    position: TeamPosition.fromWire(json['position']),
  );

  final int token;
  final String name;
  final TeamPosition position;
}

class Team {
  const Team({
    required this.id,
    required this.name,
    required this.gender,
    this.parent,
    this.hasHadMembers = false,
    this.members = const [],
  });

  factory Team.fromJson(Json json) {
    final parent = json['parent'] as Json?;
    return Team(
      id: json['id'] as int,
      name: json['name'] as String,
      gender: json['gender'] as int,
      parent: parent == null
          ? null
          : TeamRef(id: parent['id'] as int, name: parent['name'] as String),
      hasHadMembers: json['has_had_members'] as bool,
      members: _list(json['members'], TeamMember.fromJson),
    );
  }

  final int id;
  final String name;
  final int gender;
  final TeamRef? parent;

  /// Any membership ever, ended ones included: the side is then fixed.
  final bool hasHadMembers;
  final List<TeamMember> members;

  Team withParent(TeamRef? parent) => Team(
    id: id,
    name: name,
    gender: gender,
    parent: parent,
    hasHadMembers: hasHadMembers,
    members: members,
  );
}

/// The present teams of the sides the caller reaches.
class TeamsList {
  const TeamsList({required this.genders, required this.teams});

  factory TeamsList.fromJson(Object? body) {
    final json = body as Json;
    return TeamsList(
      genders: List<int>.from(json['genders'] as List),
      teams: _list(json['teams'], Team.fromJson),
    );
  }

  final List<int> genders;
  final List<Team> teams;

  Team? find(int id) {
    for (final team in teams) {
      if (team.id == id) return team;
    }
    return null;
  }

  /// With [team] as a write answered it: added or replaced, in the server's
  /// order, and its child teams showing its name.
  TeamsList put(Team team) {
    final next = [
      for (final t in teams)
        if (t.id != team.id)
          t.parent?.id == team.id
              ? t.withParent(TeamRef(id: team.id, name: team.name))
              : t,
      team,
    ];
    next.sort((a, b) {
      if (a.gender != b.gender) return a.gender - b.gender;
      final byName = a.name.toLowerCase().compareTo(b.name.toLowerCase());
      return byName != 0 ? byName : a.id - b.id;
    });
    return TeamsList(genders: genders, teams: next);
  }

  /// Without a closed team; its child teams stay, shown without a parent.
  TeamsList without(int id) => TeamsList(
    genders: genders,
    teams: [
      for (final t in teams)
        if (t.id != id) t.parent?.id == id ? t.withParent(null) : t,
    ],
  );

  /// The teams [team] may sit under: present, of its side, and neither itself
  /// nor one below it.
  List<Team> parentsFor(Team team) => [
    for (final t in teams)
      if (t.gender == team.gender && !_isAtOrBelow(t, team.id)) t,
  ];

  bool _isAtOrBelow(Team start, int id) {
    final seen = <int>{};
    Team? at = start;
    while (at != null && seen.add(at.id)) {
      if (at.id == id) return true;
      final parent = at.parent;
      at = parent == null ? null : find(parent.id);
    }
    return false;
  }
}

/// A present team of a person, as the picker shows it.
class PersonTeam {
  const PersonTeam({
    required this.teamId,
    required this.teamName,
    required this.gender,
    required this.position,
  });

  factory PersonTeam.fromJson(Json json) => PersonTeam(
    teamId: json['team_id'] as int,
    teamName: json['team_name'] as String,
    gender: json['gender'] as int,
    position: TeamPosition.fromWire(json['position']),
  );

  final int teamId;
  final String teamName;
  final int gender;
  final TeamPosition position;
}

/// What HR sees of a member, so two accounts of one person can be told apart.
class Person {
  const Person({
    required this.token,
    required this.name,
    this.city,
    this.attends = const [],
    this.teaches = const [],
    this.teams = const [],
  });

  factory Person.fromJson(Json json) => Person(
    token: json['token'] as int,
    name: json['name'] as String,
    city: json['city'] as String?,
    attends: List<String>.from(json['attends'] as List),
    teaches: List<String>.from(json['teaches'] as List),
    teams: _list(json['teams'], PersonTeam.fromJson),
  );

  final int token;
  final String name;
  final String? city;

  /// Codes of active classes.
  final List<String> attends;
  final List<String> teaches;
  final List<PersonTeam> teams;
}

/// One membership of a person, present or ended.
class Membership {
  const Membership({
    required this.teamId,
    required this.teamName,
    required this.gender,
    required this.position,
    required this.addedAt,
    this.endedAt,
    this.teamClosed = false,
  });

  factory Membership.fromJson(Json json) => Membership(
    teamId: json['team_id'] as int,
    teamName: json['team_name'] as String,
    gender: json['gender'] as int,
    position: TeamPosition.fromWire(json['position']),
    addedAt: json['added_at'] as String,
    endedAt: json['ended_at'] as String?,
    teamClosed: json['team_closed'] as bool,
  );

  final int teamId;
  final String teamName;
  final int gender;
  final TeamPosition position;
  final String addedAt;
  final String? endedAt;
  final bool teamClosed;
}

class PersonRecord {
  const PersonRecord({required this.person, required this.history});

  factory PersonRecord.fromJson(Object? body) {
    final json = body as Json;
    return PersonRecord(
      person: Person.fromJson(json['person'] as Json),
      history: _list(json['history'], Membership.fromJson),
    );
  }

  final Person person;

  /// Present teams first, then the newest ended.
  final List<Membership> history;
}

/// One of the signed-in member's own teams, with the other members.
class MyTeam {
  const MyTeam({
    required this.id,
    required this.name,
    required this.gender,
    required this.position,
    this.others = const [],
  });

  factory MyTeam.fromJson(Json json) => MyTeam(
    id: json['id'] as int,
    name: json['name'] as String,
    gender: json['gender'] as int,
    position: TeamPosition.fromWire(json['position']),
    others: _list(
      json['members'],
      (m) => (
        name: m['name'] as String,
        position: TeamPosition.fromWire(m['position']),
      ),
    ),
  );

  final int id;
  final String name;
  final int gender;
  final TeamPosition position;
  final List<({String name, TeamPosition position})> others;
}
