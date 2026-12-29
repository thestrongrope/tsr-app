// What the quiz editor holds while an admin types, and the save it becomes.

import 'package:flutter/widgets.dart';

import 'competition.dart';
import 'india_time.dart';

TextEditingController _filled(String? text) =>
    TextEditingController(text: text ?? '');

class CompetitionEpisodeForm {
  CompetitionEpisodeForm({this.id, String? startsAt, this.questionCount = 0})
    : start = _filled(indiaText(startsAt));

  /// Null until the episode is saved.
  final int? id;
  final int questionCount;
  final TextEditingController start;
}

class CompetitionPrizeForm {
  CompetitionPrizeForm({String? label, int? winners})
    : label = _filled(label),
      winners = _filled(winners?.toString());

  final TextEditingController label;
  final TextEditingController winners;
}

class CompetitionForm {
  CompetitionForm(this.quiz)
    : title = _filled(quiz.title),
      series = _filled(quiz.series),
      frame = _filled(quiz.winnersFrameUrl),
      recent = _filled('${quiz.recentWinnerEpisodes}'),
      rules = _filled(quiz.rulesText),
      registration = _filled(indiaText(quiz.registrationAt)),
      ends = _filled(indiaText(quiz.endsAt)),
      leaves = _filled(indiaText(quiz.leavesHomeAt)),
      minimum = _filled(quiz.minimumEpisodes?.toString()),
      passing = _filled('${quiz.passingPercent}'),
      countries = _filled(quiz.excludedCountries.join('\n')),
      episodes = [
        for (final e in quiz.episodes)
          CompetitionEpisodeForm(
            id: e.id,
            startsAt: e.startsAt,
            questionCount: e.questionCount,
          ),
      ],
      // A Mega quiz has one list of daily winners, a single field.
      prizes = quiz.isMega
          ? [
              CompetitionPrizeForm(
                label: 'Daily',
                winners: quiz.prizes.firstOrNull?.winners,
              ),
            ]
          : [
              for (final p in quiz.prizes)
                CompetitionPrizeForm(label: p.label, winners: p.winners),
            ];

  /// The quiz as the server last answered it.
  final Competition quiz;
  final TextEditingController title;
  final TextEditingController series;
  final TextEditingController frame;
  final TextEditingController recent;
  final TextEditingController rules;
  final TextEditingController registration;
  final TextEditingController ends;
  final TextEditingController leaves;
  final TextEditingController minimum;
  final TextEditingController passing;
  final TextEditingController countries;
  final List<CompetitionEpisodeForm> episodes;
  final List<CompetitionPrizeForm> prizes;

  /// Controllers of removed rows: their fields may still be on screen.
  final List<TextEditingController> _removed = [];

  /// Set once the admin agreed that a removed episode's questions go too.
  bool _removeQuestions = false;

  void addEpisode() => episodes.add(CompetitionEpisodeForm());

  void removeEpisode(int index) {
    final episode = episodes.removeAt(index);
    _removeQuestions = _removeQuestions || episode.questionCount > 0;
    _removed.add(episode.start);
  }

  void addPrize() => prizes.add(CompetitionPrizeForm());

  void removePrize(int index) {
    final prize = prizes.removeAt(index);
    _removed.addAll([prize.label, prize.winners]);
  }

  static String? _time(TextEditingController field, String name) {
    try {
      return indiaIso(field.text);
    } on FormatException {
      throw FormatException('$name: type a date and time as 2027-01-05 19:00.');
    }
  }

  /// The most the server reads as a number.
  static const _maxNumber = 2147483647;

  static int? _number(TextEditingController field, String refusal) {
    final text = field.text.trim();
    if (text.isEmpty) return null;
    final number = int.tryParse(text);
    if (number == null || number.abs() > _maxNumber) {
      throw FormatException(refusal);
    }
    return number;
  }

  static String? _textOrNull(TextEditingController field) {
    final text = field.text.trim();
    return text.isEmpty ? null : text;
  }

  /// The whole quiz as a save sends it. Throws [FormatException], in words for
  /// the admin, when a date or a number cannot be read.
  Map<String, dynamic> body() => {
    'version': quiz.version,
    'title': title.text,
    'series': series.text,
    'winners_frame_url': _textOrNull(frame),
    'registration_at': _time(registration, 'Registration opens'),
    'ends_at': _time(
      ends,
      quiz.isMega ? 'Winner announcement episode starts' : 'Quiz ends',
    ),
    'leaves_home_at': _time(leaves, 'Leaves the Home screen'),
    'passing_percent': _number(
      passing,
      'Passing score (percent): type a whole number.',
    ),
    'prizes': [
      for (final (index, prize) in prizes.indexed)
        {
          'label': prize.label.text,
          'winners': _number(
            prize.winners,
            quiz.isMega
                ? 'Daily winners for each episode: type a whole number.'
                : 'Prize ${index + 1}: the number of winners must be a whole number.',
          ),
        },
    ],
    'recent_winner_episodes': _number(
      recent,
      'Past episodes whose winners are left out: type a whole number.',
    ),
    'rules_text': rules.text,
    'excluded_countries': [
      for (final line in countries.text.split('\n'))
        if (line.trim().isNotEmpty) line.trim(),
    ],
    'minimum_episodes': _number(
      minimum,
      'Episodes to pass for the overall prizes: type a whole number.',
    ),
    'episodes': [
      for (final (index, episode) in episodes.indexed)
        {
          'id': episode.id,
          'starts_at': _time(
            episode.start,
            quiz.isMega ? 'Episode ${index + 1} starts' : 'Quiz starts',
          ),
        },
    ],
    'remove_questions': _removeQuestions,
  };

  void dispose() {
    for (final field in [
      title,
      series,
      frame,
      recent,
      rules,
      registration,
      ends,
      leaves,
      minimum,
      passing,
      countries,
      for (final episode in episodes) episode.start,
      for (final prize in prizes) ...[prize.label, prize.winners],
      ..._removed,
    ]) {
      field.dispose();
    }
  }
}
