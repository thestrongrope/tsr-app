// `GET /admin/quiz/stats` and `GET /admin/quiz/stats/members` (QSTATS-R1 to
// R8): the quiz competition's participation by city, and the members behind a
// city or the winners. Shapes: domains/assessment/spec/api.yaml. The member
// items carry contact details: they are shown on the stats screens only and
// never logged.

String? _textOrNull(Object? value) =>
    value is String && value.isNotEmpty ? value : null;

String _text(Object? value) => value is String ? value : '';

int _int(Object? value) => value is int ? value : 0;

/// `{"1": 3, "2": 1}` as a map keyed by episode number.
Map<int, int> _byEpisode(Object? value) {
  if (value is! Map) return const {};
  final result = <int, int>{};
  for (final entry in value.entries) {
    final episode = int.tryParse('${entry.key}');
    if (episode != null) result[episode] = _int(entry.value);
  }
  return result;
}

/// A total and its count per episode (participants, valid members, winners).
class QuizStatsCount {
  const QuizStatsCount({required this.total, required this.byEpisode});

  final int total;
  final Map<int, int> byEpisode;

  factory QuizStatsCount.fromJson(Object? json) {
    final map = json is Map<String, dynamic> ? json : const <String, dynamic>{};
    return QuizStatsCount(
      total: _int(map['total']),
      byEpisode: _byEpisode(map['by_episode']),
    );
  }
}

class QuizStatsCity {
  const QuizStatsCity({
    required this.rank,
    required this.city,
    required this.total,
    required this.byEpisode,
  });

  final int rank;

  /// "City, Country" as the server groups it; empty when it cannot be read.
  final String city;
  final int total;
  final Map<int, int> byEpisode;

  factory QuizStatsCity.fromJson(Map<String, dynamic> json) => QuizStatsCity(
    rank: _int(json['rank']),
    city: _text(json['city']),
    total: _int(json['total']),
    byEpisode: _byEpisode(json['by_episode']),
  );
}

class QuizStats {
  const QuizStats({
    required this.quizDay,
    required this.statsAsOf,
    required this.participants,
    required this.valid,
    required this.winners,
    required this.cities,
  });

  final int quizDay;

  /// The scoreboard's download time as the server stored it, null when
  /// nothing was downloaded.
  final String? statsAsOf;
  final QuizStatsCount participants;
  final QuizStatsCount valid;
  final QuizStatsCount winners;
  final List<QuizStatsCity> cities;

  /// The page shows a column per episode only from the second episode on.
  bool get showEpisodes => quizDay > 1;

  /// The episode columns: 1 to [quizDay].
  List<int> get episodes => [for (var i = 1; i <= quizDay; i++) i];

  factory QuizStats.fromJson(Object? json) {
    if (json is! Map<String, dynamic> ||
        json['totals'] is! Map ||
        json['cities'] is! List) {
      throw const FormatException('Unexpected quiz stats response');
    }
    final totals = json['totals'] as Map<String, dynamic>;
    return QuizStats(
      quizDay: _int(json['quiz_day']),
      statsAsOf: _textOrNull(json['stats_as_of']),
      participants: QuizStatsCount.fromJson(totals['participants']),
      valid: QuizStatsCount.fromJson(totals['valid']),
      winners: QuizStatsCount.fromJson(totals['winners']),
      cities: (json['cities'] as List)
          .map((e) => QuizStatsCity.fromJson(e as Map<String, dynamic>))
          .toList(),
    );
  }
}

class QuizStatsMember {
  const QuizStatsMember({
    required this.token,
    required this.name,
    required this.email,
    required this.mobile,
    required this.language,
    required this.gender,
    required this.ageRange,
    required this.zip,
    required this.city,
    required this.country,
    required this.classCode,
    required this.episode,
    required this.prize,
  });

  final int token;
  final String? name;
  final String? email;
  final String? mobile;
  final String? language;
  final String? gender;
  final String? ageRange;
  final String? zip;
  final String? city;
  final String? country;
  final String? classCode;

  /// Only on the winners list.
  final String? episode;
  final String? prize;

  factory QuizStatsMember.fromJson(Map<String, dynamic> json) =>
      QuizStatsMember(
        token: _int(json['token']),
        name: _textOrNull(json['name']),
        email: _textOrNull(json['email']),
        mobile: _textOrNull(json['mobile']),
        language: _textOrNull(json['language']),
        gender: _textOrNull(json['gender']),
        ageRange: _textOrNull(json['age_range']),
        zip: _textOrNull(json['zip']),
        city: _textOrNull(json['city']),
        country: _textOrNull(json['country']),
        classCode: _textOrNull(json['class']),
        episode: json['episode'] == null ? null : '${json['episode']}',
        prize: json['prize'] == null ? null : '${json['prize']}',
      );
}

class QuizStatsMembersPage {
  const QuizStatsMembersPage({
    required this.total,
    required this.page,
    required this.hasNext,
    required this.items,
  });

  final int total;
  final int page;
  final bool hasNext;
  final List<QuizStatsMember> items;

  factory QuizStatsMembersPage.fromJson(Object? json) {
    if (json is! Map<String, dynamic> ||
        json['items'] is! List ||
        json['total'] is! int) {
      throw const FormatException('Unexpected quiz stats members response');
    }
    return QuizStatsMembersPage(
      total: json['total'] as int,
      page: json['page'] as int? ?? 1,
      hasNext: json['hasNext'] == true,
      items: (json['items'] as List)
          .map((e) => QuizStatsMember.fromJson(e as Map<String, dynamic>))
          .toList(),
    );
  }
}
