// A quiz of our own as a member sees it: `/competitions/{id}/...`. Strict: an
// answer is matched to a question by its id, so a missing one throws.

Map<String, dynamic> _map(Object? value) => value as Map<String, dynamic>;

List<Object?> _list(Object? value) => value as List<Object?>;

List<String> _texts(Object? value) => _list(value).cast<String>();

class QuizQuestionView {
  const QuizQuestionView({
    required this.id,
    required this.text,
    required this.options,
  });

  final int id;
  final String text;
  final List<String> options;

  factory QuizQuestionView.fromJson(Object? json) {
    final map = _map(json);
    return QuizQuestionView(
      id: map['id'] as int,
      text: map['text'] as String,
      options: _texts(map['options']),
    );
  }
}

/// A question once entered, with the member's option (from 1, null when not
/// answered) and the correct one.
class QuizAnswerView {
  const QuizAnswerView({
    required this.text,
    required this.options,
    required this.correctOption,
    this.yourOption,
  });

  final String text;
  final List<String> options;
  final int? yourOption;
  final int correctOption;

  factory QuizAnswerView.fromJson(Object? json) {
    final map = _map(json);
    return QuizAnswerView(
      text: map['text'] as String,
      options: _texts(map['options']),
      yourOption: map['your_option'] as int?,
      correctOption: map['correct_option'] as int,
    );
  }
}

class QuizResult {
  const QuizResult({
    required this.correct,
    required this.questions,
    required this.passed,
    required this.answers,
  });

  final int correct;
  final int questions;
  final bool passed;
  final List<QuizAnswerView> answers;

  factory QuizResult.fromJson(Object? json) {
    final map = _map(json);
    return QuizResult(
      correct: map['correct'] as int,
      questions: map['questions'] as int,
      passed: map['passed'] as bool,
      answers: [
        for (final answer in _list(map['answers']))
          QuizAnswerView.fromJson(answer),
      ],
    );
  }
}

/// One episode on the list of a quiz's episodes; the score once entered.
class QuizOverviewEpisode {
  const QuizOverviewEpisode({
    required this.number,
    required this.state,
    this.startsAt,
    this.correct,
    this.questions,
    this.passed,
  });

  final int number;
  final String state;
  final String? startsAt;
  final int? correct;
  final int? questions;
  final bool? passed;
}

/// A quiz's episodes as the signed-in member sees them.
class QuizOverview {
  const QuizOverview({
    required this.kind,
    required this.title,
    required this.passed,
    required this.canAnswer,
    required this.episodes,
    this.endsAt,
    this.minimum,
    this.reason,
    this.bannerUrl,
  });

  final String kind;
  final String title;

  /// When the winners are announced.
  final String? endsAt;
  final int passed;

  /// The episodes to pass for the overall prizes; null for a Grand quiz.
  final int? minimum;
  final int canAnswer;

  /// Why the member cannot win, or cannot enter.
  final String? reason;
  final String? bannerUrl;
  final List<QuizOverviewEpisode> episodes;

  factory QuizOverview.fromJson(Object? json) {
    final map = _map(json);
    return QuizOverview(
      kind: map['kind'] as String,
      title: map['title'] as String,
      endsAt: map['ends_at'] as String?,
      passed: map['passed'] as int,
      minimum: map['minimum'] as int?,
      canAnswer: map['can_answer'] as int,
      reason: map['reason'] as String?,
      bannerUrl: map['banner_url'] as String?,
      episodes: [
        for (final episode in _list(map['episodes']).map(_map))
          QuizOverviewEpisode(
            number: episode['number'] as int,
            state: episode['state'] as String,
            startsAt: episode['starts_at'] as String?,
            correct: episode['correct'] as int?,
            questions: episode['questions'] as int?,
            passed: episode['passed'] as bool?,
          ),
      ],
    );
  }
}

/// One episode as the signed-in member sees it. [state] is `upcoming`,
/// `not_ready`, `open`, `entered`, `closed` or `excluded`.
class QuizEpisodeView {
  const QuizEpisodeView({
    required this.title,
    required this.state,
    required this.serverTime,
    this.startsAt,
    this.endsAt,
    this.reason,
    this.questions = const [],
    this.result,
    this.bannerUrl,
    this.kind = 'grand',
  });

  /// `grand` or `mega`.
  final String kind;
  final String title;
  final String state;
  final String serverTime;
  final String? startsAt;
  final String? endsAt;

  /// Why the member cannot win, or cannot enter.
  final String? reason;
  final List<QuizQuestionView> questions;
  final QuizResult? result;

  /// The banner's address on the API, or null when the quiz has none.
  final String? bannerUrl;

  factory QuizEpisodeView.fromJson(Object? json) {
    final map = _map(json);
    return QuizEpisodeView(
      title: map['title'] as String,
      state: map['state'] as String,
      serverTime: map['server_time'] as String,
      startsAt: map['starts_at'] as String?,
      endsAt: map['ends_at'] as String?,
      reason: map['reason'] as String?,
      questions: [
        for (final q in _list(map['questions'] ?? const <Object?>[]))
          QuizQuestionView.fromJson(q),
      ],
      result: map['result'] == null ? null : QuizResult.fromJson(map['result']),
      bannerUrl: map['banner_url'] as String?,
      kind: map['kind'] as String? ?? 'grand',
    );
  }
}

class QuizRulesSection {
  const QuizRulesSection({required this.heading, required this.lines});

  final String heading;
  final List<String> lines;
}

class QuizRules {
  const QuizRules({
    required this.title,
    required this.intro,
    required this.sections,
    required this.addedText,
    this.bannerUrl,
  });

  final String title;
  final String intro;
  final List<QuizRulesSection> sections;
  final String addedText;
  final String? bannerUrl;

  factory QuizRules.fromJson(Object? json) {
    final map = _map(json);
    return QuizRules(
      title: map['title'] as String,
      intro: map['intro'] as String,
      sections: [
        for (final section in _list(map['sections']).map(_map))
          QuizRulesSection(
            heading: section['heading'] as String,
            lines: _texts(section['lines']),
          ),
      ],
      addedText: map['added_text'] as String,
      bannerUrl: map['banner_url'] as String?,
    );
  }
}
