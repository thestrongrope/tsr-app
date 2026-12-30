// What the questions editor holds while an admin types.

import 'package:flutter/widgets.dart';

import 'competition.dart';

class QuestionForm {
  QuestionForm([CompetitionQuestion? question])
    : text = TextEditingController(text: question?.text),
      options = [
        for (final option in question?.options ?? const ['', ''])
          TextEditingController(text: option),
      ],
      correct = question?.correctOption,
      id = question?.id;

  /// Null for a question that is not saved yet.
  int? id;

  static const minOptions = 2;
  static const maxOptions = 6;

  final TextEditingController text;
  final List<TextEditingController> options;

  /// The number of the correct option, from 1; null until marked.
  int? correct;

  /// Controllers of removed options: their fields may still be on screen.
  final List<TextEditingController> _removed = [];

  void addOption() => options.add(TextEditingController());

  void removeOption(int index) {
    _removed.add(options.removeAt(index));
    final marked = correct;
    if (marked == index + 1) {
      correct = null;
    } else if (marked != null && marked > index + 1) {
      correct = marked - 1;
    }
  }

  void dispose() {
    for (final field in [text, ...options, ..._removed]) {
      field.dispose();
    }
  }
}

class QuestionListForm {
  QuestionListForm(CompetitionQuestions read)
    : version = read.version,
      entries = read.entries,
      questions = [for (final q in read.questions) QuestionForm(q)];

  /// How many members have answered these questions.
  int entries;

  /// The quiz's version the next save is made on.
  int version;
  final List<QuestionForm> questions;
  final List<QuestionForm> _removed = [];

  void add() => questions.add(QuestionForm());

  void remove(int index) => _removed.add(questions.removeAt(index));

  /// Every question as typed. Throws [FormatException], in words for the
  /// admin, for one that is not complete.
  List<CompetitionQuestion> questionsToSave() => [
    for (final (index, question) in questions.indexed)
      _complete(index + 1, question),
  ];

  static CompetitionQuestion _complete(int number, QuestionForm question) {
    final text = question.text.text.trim();
    final options = [for (final o in question.options) o.text.trim()];
    if (text.isEmpty) {
      throw FormatException('Question $number: type the question.');
    }
    if (options.any((o) => o.isEmpty)) {
      throw FormatException('Question $number: fill in every option.');
    }
    if (question.correct == null) {
      throw FormatException('Question $number: mark the correct option.');
    }
    return CompetitionQuestion(
      id: question.id,
      text: text,
      options: options,
      correctOption: question.correct,
    );
  }

  void dispose() {
    for (final question in [...questions, ..._removed]) {
      question.dispose();
    }
  }
}
