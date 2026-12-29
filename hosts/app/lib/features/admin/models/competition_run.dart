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
    this.message,
  });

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
  final String? message;

  bool get hasWinners => prizes.any((p) => p.winners.isNotEmpty);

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
      prizes: [
        for (final prize in _list(map['prizes']).map(_map))
          CompetitionRunPrize(
            prize: prize['prize'] as int,
            label: prize['label'] as String,
            count: prize['count'] as int,
            winners: [
              for (final winner in _list(prize['winners']).map(_map))
                CompetitionWinner(
                  place: winner['place'] as int,
                  token: winner['token'] as int,
                  name: winner['name'] as String,
                  city: winner['city'] as String,
                  passes: winner['passes'] as bool,
                ),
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
