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

/// How often a team or group should meet, set by HR; null is not set.
enum Rhythm {
  weekly('weekly', 'Weekly'),
  fortnightly('fortnightly', 'Every two weeks'),
  monthly('monthly', 'Monthly'),
  whenNeeded('when_needed', 'When needed'),
  doesNotMeet('does_not_meet', 'Does not meet');

  const Rhythm(this.wire, this.label);

  final String wire;
  final String label;

  static Rhythm? fromWire(Object? value) =>
      values.where((r) => r.wire == value).firstOrNull;

  static String labelOf(Rhythm? rhythm) => rhythm?.label ?? 'Not set';
}

/// Gender 1 is gents, 2 is ladies.
String sideLabel(int gender) => gender == 1 ? 'Gents' : 'Ladies';

typedef Json = Map<String, dynamic>;

List<T> _list<T>(Object? value, T Function(Json) read) => [
  for (final item in value as List) read(item as Json),
];

class TeamMember {
  const TeamMember({
    required this.token,
    required this.name,
    required this.position,
    this.standIn,
  });

  factory TeamMember.fromJson(Json json) {
    final standIn = json['stand_in'] as Json?;
    return TeamMember(
      token: json['token'] as int,
      name: json['name'] as String,
      position: TeamPosition.fromWire(json['position']),
      standIn: standIn == null
          ? null
          : (token: standIn['token'] as int, name: standIn['name'] as String),
    );
  }

  final int token;
  final String name;
  final TeamPosition position;

  /// Who acts for them in this team; only a coordinator can have one.
  final ({int token, String name})? standIn;
}

class Team {
  const Team({
    required this.id,
    required this.name,
    required this.gender,
    this.hasHadMembers = false,
    this.members = const [],
    this.rhythm,
  });

  factory Team.fromJson(Json json) => Team(
    id: json['id'] as int,
    name: json['name'] as String,
    gender: json['gender'] as int,
    hasHadMembers: json['has_had_members'] as bool,
    members: _list(json['members'], TeamMember.fromJson),
    rhythm: Rhythm.fromWire(json['rhythm']),
  );

  final int id;
  final String name;
  final int gender;

  /// Any membership ever, ended ones included: the side is then fixed.
  final bool hasHadMembers;
  final List<TeamMember> members;
  final Rhythm? rhythm;
}

/// A person of a group: its lead, a present coordinator of one of its teams,
/// a coordinator's stand-in, or more than one of these.
class GroupPerson {
  const GroupPerson({
    required this.token,
    required this.name,
    this.coordinates = const [],
    this.lead = false,
    this.standsIn = const [],
  });

  factory GroupPerson.fromJson(Json json) => GroupPerson(
    token: json['token'] as int,
    name: json['name'] as String,
    coordinates: List<int>.from(json['coordinates'] as List),
    lead: json['lead'] == true,
    standsIn: _list(
      json['stands_in'] ?? const [],
      (s) => (teamId: s['team_id'] as int, coordinator: s['for'] as String),
    ),
  );

  final int token;
  final String name;

  /// Ids of the group's teams they coordinate now.
  final List<int> coordinates;

  /// The one person HR names to lead the group.
  final bool lead;

  /// The coordinators of the group's teams they stand in for.
  final List<({int teamId, String coordinator})> standsIn;
}

/// Teams HR put together, and the people the server works out from them.
class TeamGroup {
  const TeamGroup({
    required this.id,
    required this.name,
    required this.gender,
    this.teams = const [],
    this.people = const [],
    this.rhythm,
  });

  factory TeamGroup.fromJson(Json json) => TeamGroup(
    id: json['id'] as int,
    name: json['name'] as String,
    gender: json['gender'] as int,
    teams: _list(
      json['teams'],
      (t) => (id: t['id'] as int, name: t['name'] as String),
    ),
    people: _list(json['people'], GroupPerson.fromJson),
    rhythm: Rhythm.fromWire(json['rhythm']),
  );

  final int id;
  final String name;
  final int gender;
  final List<({int id, String name})> teams;
  final List<GroupPerson> people;
  final Rhythm? rhythm;

  bool holds(int teamId) => teams.any((t) => t.id == teamId);
}

/// The server's order: by side, then name, then id.
int _order((int, String, int) a, (int, String, int) b) {
  if (a.$1 != b.$1) return a.$1 - b.$1;
  final byName = a.$2.toLowerCase().compareTo(b.$2.toLowerCase());
  return byName != 0 ? byName : a.$3 - b.$3;
}

/// The present teams and groups of the sides the caller reaches.
class TeamsList {
  const TeamsList({
    required this.genders,
    required this.teams,
    this.groups = const [],
  });

  factory TeamsList.fromJson(Object? body) {
    final json = body as Json;
    return TeamsList(
      genders: List<int>.from(json['genders'] as List),
      teams: _list(json['teams'], Team.fromJson),
      // An older server sends none.
      groups: _list(json['groups'] ?? const [], TeamGroup.fromJson),
    );
  }

  final List<int> genders;
  final List<Team> teams;
  final List<TeamGroup> groups;

  Team? find(int id) {
    for (final team in teams) {
      if (team.id == id) return team;
    }
    return null;
  }

  TeamGroup? findGroup(int id) {
    for (final group in groups) {
      if (group.id == id) return group;
    }
    return null;
  }

  /// With [team] as a write answered it, added or replaced.
  TeamsList put(Team team) => _with(
    teams:
        [
          for (final t in teams)
            if (t.id != team.id) t,
          team,
        ]..sort(
          (a, b) => _order((a.gender, a.name, a.id), (b.gender, b.name, b.id)),
        ),
  );

  TeamsList without(int id) => _with(
    teams: [
      for (final t in teams)
        if (t.id != id) t,
    ],
  );

  TeamsList putGroup(TeamGroup group) => _with(
    groups:
        [
          for (final g in groups)
            if (g.id != group.id) g,
          group,
        ]..sort(
          (a, b) => _order((a.gender, a.name, a.id), (b.gender, b.name, b.id)),
        ),
  );

  TeamsList withoutGroup(int id) => _with(
    groups: [
      for (final g in groups)
        if (g.id != id) g,
    ],
  );

  TeamsList _with({List<Team>? teams, List<TeamGroup>? groups}) => TeamsList(
    genders: genders,
    teams: teams ?? this.teams,
    groups: groups ?? this.groups,
  );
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
    this.myStandIn,
    this.youStandInFor = const [],
    this.canSchedule = false,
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
        memberId: m['member_id'] as int?,
      ),
    ),
    myStandIn: json['my_stand_in'] as String?,
    youStandInFor: List<String>.from(
      json['you_stand_in_for'] as List? ?? const [],
    ),
    // An older server sends none.
    canSchedule: json['can_schedule'] == true,
  );

  final int id;
  final String name;
  final int gender;
  final TeamPosition position;

  /// `memberId` names a membership, not a member; sent only in a team the
  /// caller coordinates.
  final List<({String name, TeamPosition position, int? memberId})> others;

  /// Their own stand-in, when they coordinate the team.
  final String? myStandIn;

  /// The coordinators the caller stands in for.
  final List<String> youStandInFor;

  /// The caller may schedule this team's meetings.
  final bool canSchedule;
}

/// One of the groups the signed-in member is among the people of.
class MyGroup {
  const MyGroup({
    required this.id,
    required this.name,
    required this.gender,
    this.teams = const [],
    this.others = const [],
    this.youLead = false,
    this.canSchedule = false,
  });

  factory MyGroup.fromJson(Json json) => MyGroup(
    id: json['id'] as int,
    name: json['name'] as String,
    gender: json['gender'] as int,
    teams: _list(json['teams'], (t) => t['name'] as String),
    others: _list(
      json['people'],
      (p) => (
        name: p['name'] as String,
        lead: p['lead'] == true,
        standsInFor: List<String>.from(p['for'] as List? ?? const []),
      ),
    ),
    youLead: json['you_lead'] == true,
    canSchedule: json['can_schedule'] == true,
  );

  final int id;
  final String name;
  final int gender;
  final List<String> teams;
  final List<({String name, bool lead, List<String> standsInFor})> others;
  final bool youLead;

  /// The caller may schedule this group's meetings.
  final bool canSchedule;
}

/// `/me/teams`: the member's teams and groups.
class MyTeams {
  const MyTeams({this.teams = const [], this.groups = const []});

  factory MyTeams.fromJson(Object? body) {
    final json = body as Json;
    return MyTeams(
      teams: _list(json['teams'], MyTeam.fromJson),
      // An older server sends none.
      groups: _list(json['groups'] ?? const [], MyGroup.fromJson),
    );
  }

  final List<MyTeam> teams;
  final List<MyGroup> groups;

  bool get isEmpty => teams.isEmpty && groups.isEmpty;
}
