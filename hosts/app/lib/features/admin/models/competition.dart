// A quiz of our own as `/admin/competitions` sends it. Strict about the parts a
// save sends back: a missing id, version or episode throws, so nothing is saved
// over with a guess.

Map<String, dynamic> _map(Object? value) => value as Map<String, dynamic>;

List<Object?> _list(Object? value) => value as List<Object?>;

String _text(Object? value) => value is String ? value : '';

/// The kind of a quiz, fixed once it is created.
const String grandKind = 'grand';
const String megaKind = 'mega';

String competitionKindName(String kind) => kind == megaKind ? 'Mega' : 'Grand';

const String liveState = 'live';
const String testingState = 'testing';

/// The one look of the winners reveal for a quiz of our own.
const Map<String, String> ownQuizColors = {
  'heading': '#ae3242',
  'sub_heading': '#510d25',
  'heading_text': '#ffffff',
  'odd': '#ffd89b',
  'even': '#ffedd2',
  'background': '#ffffff',
  'text': '#000000',
};

/// One quiz in the list.
class CompetitionSummary {
  const CompetitionSummary({
    required this.id,
    required this.kind,
    required this.title,
    this.state = testingState,
    this.endsAt,
    this.warning,
  });

  final int id;
  final String kind;
  final String title;
  final String state;
  final String? endsAt;

  /// Says which episodes of this live quiz have no questions.
  final String? warning;

  factory CompetitionSummary.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionSummary(
      id: map['id'] as int,
      kind: map['kind'] as String,
      title: _text(map['title']),
      state: map['state'] as String,
      endsAt: map['ends_at'] as String?,
      warning: map['warning'] as String?,
    );
  }
}

/// A page of the list, newest first.
class CompetitionPage {
  const CompetitionPage({required this.items, required this.hasNext});

  final List<CompetitionSummary> items;
  final bool hasNext;

  factory CompetitionPage.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionPage(
      items: [
        for (final item in _list(map['items']))
          CompetitionSummary.fromJson(item),
      ],
      hasNext: map['hasNext'] == true,
    );
  }
}

class CompetitionEpisode {
  const CompetitionEpisode({
    required this.id,
    required this.number,
    this.startsAt,
    this.questionCount = 0,
  });

  final int id;
  final int number;
  final String? startsAt;
  final int questionCount;

  factory CompetitionEpisode.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionEpisode(
      id: map['id'] as int,
      number: map['number'] as int,
      startsAt: map['starts_at'] as String?,
      questionCount: map['question_count'] as int,
    );
  }
}

class CompetitionPrize {
  const CompetitionPrize({required this.label, this.winners});

  final String label;
  final int? winners;
}

/// A quiz's settings, its episodes and what it still lacks.
class Competition {
  const Competition({
    required this.id,
    required this.kind,
    required this.title,
    required this.series,
    required this.passingPercent,
    required this.recentWinnerEpisodes,
    required this.state,
    required this.version,
    required this.episodes,
    this.winnersFrameUrl,
    this.registrationAt,
    this.endsAt,
    this.leavesHomeAt,
    this.prizes = const [],
    this.excludedCountries = const [],
    this.minimumEpisodes,
    this.missing = const [],
    this.rulesText = '',
    this.bannerUrl,
  });

  final int id;
  final String kind;
  final String title;
  final String series;
  final String? winnersFrameUrl;

  final String state;
  final int recentWinnerEpisodes;
  final String rulesText;
  final String? registrationAt;
  final String? endsAt;
  final String? leavesHomeAt;
  final int passingPercent;
  final List<CompetitionPrize> prizes;
  final List<String> excludedCountries;

  /// Null means all of them.
  final int? minimumEpisodes;
  final int version;
  final List<CompetitionEpisode> episodes;
  final List<String> missing;

  /// The banner's address on the API, or null when the quiz has none.
  /// [winnersFrameUrl] is the winners frame's.
  final String? bannerUrl;

  bool get isMega => kind == megaKind;

  factory Competition.fromJson(Object? json) {
    final map = _map(json);
    return Competition(
      id: map['id'] as int,
      kind: map['kind'] as String,
      title: _text(map['title']),
      series: _text(map['series']),
      winnersFrameUrl: map['winners_frame_url'] as String?,
      state: map['state'] as String,
      recentWinnerEpisodes: map['recent_winner_episodes'] as int,
      rulesText: _text(map['rules_text']),
      registrationAt: map['registration_at'] as String?,
      endsAt: map['ends_at'] as String?,
      leavesHomeAt: map['leaves_home_at'] as String?,
      passingPercent: map['passing_percent'] as int,
      prizes: [
        for (final prize in _list(map['prizes']).map(_map))
          CompetitionPrize(
            label: _text(prize['label']),
            winners: prize['winners'] as int?,
          ),
      ],
      excludedCountries: _list(map['excluded_countries']).cast<String>(),
      minimumEpisodes: map['minimum_episodes'] as int?,
      version: map['version'] as int,
      episodes: [
        for (final episode in _list(map['episodes']))
          CompetitionEpisode.fromJson(episode),
      ],
      missing: _list(map['missing']).cast<String>(),
      bannerUrl: map['banner_url'] as String?,
    );
  }
}

/// A quiz theme: the name, rules text and pictures a quiz that picks it takes
/// copies of.
class CompetitionTheme {
  const CompetitionTheme({
    required this.id,
    required this.version,
    required this.name,
    this.rulesText = '',
    this.bannerUrl,
    this.frameUrl,
  });

  final int id;
  final int version;
  final String name;
  final String rulesText;
  final String? bannerUrl;
  final String? frameUrl;

  factory CompetitionTheme.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionTheme(
      id: map['id'] as int,
      version: map['version'] as int,
      name: _text(map['name']),
      rulesText: _text(map['rules_text']),
      bannerUrl: map['banner_url'] as String?,
      frameUrl: map['frame_url'] as String?,
    );
  }

  static List<CompetitionTheme> list(Object? json) => [
    for (final theme in _list(_map(json)['items']))
      CompetitionTheme.fromJson(theme),
  ];
}

/// A question as typed. [correctOption] counts from 1; null until marked.
/// [id] is null until it is saved.
class CompetitionQuestion {
  const CompetitionQuestion({
    required this.text,
    required this.options,
    this.correctOption,
    this.id,
  });

  final int? id;
  final String text;
  final List<String> options;
  final int? correctOption;

  factory CompetitionQuestion.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionQuestion(
      id: map['id'] as int,
      text: _text(map['text']),
      options: _list(map['options']).cast<String>(),
      correctOption: map['correct_option'] as int,
    );
  }

  Map<String, dynamic> toJson() => {
    'id': ?id,
    'text': text,
    'options': options,
    'correct_option': correctOption,
  };
}

/// One episode's questions, the version of the quiz they were read at and how
/// many members have entered.
class CompetitionQuestions {
  const CompetitionQuestions({
    required this.version,
    required this.questions,
    this.entries = 0,
  });

  final int version;
  final int entries;
  final List<CompetitionQuestion> questions;

  factory CompetitionQuestions.fromJson(Object? json) {
    final map = _map(json);
    return CompetitionQuestions(
      version: map['version'] as int,
      entries: map['entries'] as int,
      questions: [
        for (final question in _list(map['questions']))
          CompetitionQuestion.fromJson(question),
      ],
    );
  }
}
