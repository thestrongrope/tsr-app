// A running quiz of our own as `/admin/competitions/{id}/run` sends it.

Map<String, dynamic> _map(Object? value) => value as Map<String, dynamic>;

List<Object?> _list(Object? value) => value as List<Object?>;

class CompetitionWinner {
  const CompetitionWinner({
    required this.place,
    required this.token,
    required this.name,
    required this.city,
    required this.passes,
  });

  final int place;
  final int token;
  final String name;
  final String city;

  /// False once a corrected answer leaves the winner under the passing score.
  final bool passes;
}

class CompetitionRunPrize {
  const CompetitionRunPrize({
    required this.prize,
    required this.label,
    required this.count,
    required this.winners,
  });

  final int prize;
  final String label;
  final int count;
  final List<CompetitionWinner> winners;
}

/// One episode of a Mega quiz: its numbers and its daily winners.
class CompetitionRunEpisode {
  const CompetitionRunEpisode({
    required this.number,
    required this.questions,
    required this.entries,
    required this.passed,
    required this.winners,
    this.startsAt,
  });

  final int number;
  final String? startsAt;
  final int questions;
  final int entries;
  final int passed;
  final List<CompetitionWinner> winners;
}

CompetitionWinner _winner(Object? json) {
  final winner = _map(json);
  return CompetitionWinner(
    place: winner['place'] as int,
    token: winner['token'] as int,
    name: winner['name'] as String,
    city: winner['city'] as String,
    passes: winner['passes'] as bool,
  );
}

/// A member left out of the draw, by the recent winners rule or by hand.
class CompetitionLeftOut {
  const CompetitionLeftOut({
    required this.token,
    required this.name,
    required this.reason,
  });

  final int token;
  final String name;
  final String reason;
}

/// A member who is invited to try a quiz in testing, or can be.
class CompetitionMember {
  const CompetitionMember({required this.token, required this.name});

  final int token;
  final String name;

  static List<CompetitionMember> list(Object? json) => [
    for (final member in _list(json).map(_map))
      CompetitionMember(
        token: member['token'] as int,
        name: member['name'] as String,
      ),
  ];
}

class CompetitionRun {
  const CompetitionRun({
    required this.state,
    required this.version,
    required this.entries,
    required this.passed,
    required this.canWin,
    required this.drawOffered,
    required this.canReset,
    required this.noLongerPass,
    required this.prizes,
    required this.leftOut,
    required this.invited,
    this.message,
    this.entriesClosed = false,
    this.warnings = const [],
    this.episodes = const [],
    this.mega,
    this.megaStudent,
    this.shortage,
    this.againEpisode,
    this.overallOffered = false,
    this.unpublished = 0,
    this.latestWinner = 0,
  });

  /// The drawn winners that are not on the public page yet.
  final int unpublished;

  /// Which winners this report shows; sent back when they are published.
  final int latestWinner;

  final String state;
  final int version;
  final int entries;
  final int passed;
  final int canWin;
  final bool drawOffered;
  final bool canReset;
  final int noLongerPass;
  final List<CompetitionRunPrize> prizes;
  final List<CompetitionLeftOut> leftOut;
  final List<CompetitionMember> invited;
  final String? message;

  final bool entriesClosed;

  /// Episodes of a live quiz that have no questions.
  final List<String> warnings;

  // A Mega quiz: its episodes with their daily winners, the two overall
  // winners, the episodes short of different members, the latest episode with
  // winners, and whether every episode has winners.
  final List<CompetitionRunEpisode> episodes;
  final CompetitionWinner? mega;
  final CompetitionWinner? megaStudent;
  final String? shortage;
  final int? againEpisode;
  final bool overallOffered;

  bool get hasWinners =>
      prizes.any((p) => p.winners.isNotEmpty) ||
      episodes.any((e) => e.winners.isNotEmpty) ||
      mega != null ||
      megaStudent != null;

  factory CompetitionRun.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionRun(
      state: map['state'] as String,
      version: map['version'] as int,
      entries: map['entries'] as int,
      passed: map['passed'] as int,
      canWin: map['can_win'] as int,
      drawOffered: map['draw_offered'] as bool,
      canReset: map['can_reset'] as bool,
      noLongerPass: map['no_longer_pass'] as int,
      message: map['message'] as String?,
      entriesClosed: map['entries_closed'] as bool,
      warnings: _list(map['warnings']).cast<String>(),
      episodes: [
        for (final episode in _list(map['episodes']).map(_map))
          CompetitionRunEpisode(
            number: episode['number'] as int,
            startsAt: episode['starts_at'] as String?,
            questions: episode['questions'] as int,
            entries: episode['entries'] as int,
            passed: episode['passed'] as int,
            winners: [
              for (final winner in _list(episode['winners'])) _winner(winner),
            ],
          ),
      ],
      mega: map['mega'] == null ? null : _winner(map['mega']),
      megaStudent: map['mega_student'] == null
          ? null
          : _winner(map['mega_student']),
      shortage: map['shortage'] as String?,
      againEpisode: map['again_episode'] as int?,
      overallOffered: map['overall_offered'] as bool,
      invited: CompetitionMember.list(map['invited']),
      unpublished: map['unpublished'] as int? ?? 0,
      latestWinner: map['latest_winner'] as int? ?? 0,
      prizes: [
        for (final prize in _list(map['prizes']).map(_map))
          CompetitionRunPrize(
            prize: prize['prize'] as int,
            label: prize['label'] as String,
            count: prize['count'] as int,
            winners: [
              for (final winner in _list(prize['winners'])) _winner(winner),
            ],
          ),
      ],
      leftOut: [
        for (final member in _list(map['left_out']).map(_map))
          CompetitionLeftOut(
            token: member['token'] as int,
            name: member['name'] as String,
            reason: member['reason'] as String,
          ),
      ],
    );
  }
}
