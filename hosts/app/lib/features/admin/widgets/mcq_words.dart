import 'package:flutter/material.dart';
import 'package:intl/intl.dart' show Bidi;

import '../../../core/theme/app_theme.dart';
import '../models/standard_mcqs.dart';

/// The direction a text is read in: right to left only when it has nothing but
/// Arabic, as the three languages around a verse are read left to right.
TextDirection directionOf(String text) =>
    Bidi.hasAnyRtl(text) && !Bidi.hasAnyLtr(text)
    ? TextDirection.rtl
    : TextDirection.ltr;

String mcqStateLabel(String? state) => switch (state) {
  'in_use' => 'In use',
  'draft' => 'Draft',
  'look_again' => 'Needs another look',
  _ => 'Not written',
};

/// A piece of an MCQ, in its own reading direction.
class McqWords extends StatelessWidget {
  const McqWords(this.text, {super.key, this.style});

  final String text;
  final TextStyle? style;

  @override
  Widget build(BuildContext context) => SizedBox(
    width: double.infinity,
    child: Text(text, textDirection: directionOf(text), style: style),
  );
}

/// One question in one language: the question, the right answer marked, the
/// other answers each with its reason.
class McqQuestionCard extends StatelessWidget {
  const McqQuestionCard({
    super.key,
    required this.number,
    required this.question,
    this.language,
  });

  final int number;
  final McqQuestion question;

  /// Named above the question where the languages stand under each other.
  final McqLanguage? language;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final others = [
      (question.option1, question.reason1),
      (question.option2, question.reason2),
      (question.option3, question.reason3),
    ];
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              language == null ? '$number' : '$number · ${language!.label}',
              style: theme.textTheme.labelMedium,
            ),
            McqWords(question.question, style: theme.textTheme.titleSmall),
            const SizedBox(height: 8),
            Text(
              'Right answer',
              style: theme.textTheme.labelSmall?.copyWith(
                color: AppTheme.secondaryGreen,
              ),
            ),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(
                  Icons.check_circle,
                  size: 18,
                  color: AppTheme.secondaryGreen,
                ),
                const SizedBox(width: 6),
                Expanded(child: McqWords(question.answer)),
              ],
            ),
            for (final (option, reason) in others)
              if (option.isNotEmpty || reason.isNotEmpty)
                Padding(
                  padding: const EdgeInsets.only(top: 6, left: 24),
                  child: Column(
                    children: [
                      McqWords(option),
                      if (reason.isNotEmpty)
                        McqWords(reason, style: theme.textTheme.bodySmall),
                    ],
                  ),
                ),
          ],
        ),
      ),
    );
  }
}
