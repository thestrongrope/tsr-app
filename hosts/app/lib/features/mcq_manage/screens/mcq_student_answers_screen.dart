import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/mcq_manage.dart';
import '../providers/mcq_manage_provider.dart';

/// One student's answers to a quiz beside the correct answers, for the
/// teacher or class admin (MCQS-R3, MCQS-R7). No mobile number or email.
class McqStudentAnswersScreen extends ConsumerWidget {
  final int quizId;
  final int token;

  const McqStudentAnswersScreen({
    super.key,
    required this.quizId,
    required this.token,
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final key = (quizId: quizId, token: token);
    final answersAsync = ref.watch(mcqStudentAnswersProvider(key));

    return Scaffold(
      appBar: AppBar(title: const Text('Student answers')),
      body: ReadingWidth(
        child: answersAsync.when(
          data: (data) => _AnswersBody(data: data),
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (error, _) => AppErrorView(
            error: error,
            onRetry: () => ref.invalidate(mcqStudentAnswersProvider(key)),
          ),
        ),
      ),
    );
  }
}

class _AnswersBody extends StatelessWidget {
  final McqStudentAnswers data;

  const _AnswersBody({required this.data});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return ListView(
      padding: withTabBarInset(context, const EdgeInsets.all(16)),
      children: [
        Text(
          data.studentName,
          style: theme.textTheme.titleLarge?.copyWith(
            fontWeight: FontWeight.w700,
          ),
        ),
        const SizedBox(height: 4),
        Text(
          'Token ${data.studentToken}',
          style: theme.textTheme.bodySmall?.copyWith(
            color: AppTheme.mediumText,
          ),
        ),
        const SizedBox(height: 4),
        Text(
          data.quizName,
          style: theme.textTheme.bodyMedium?.copyWith(
            color: AppTheme.mediumText,
          ),
        ),
        const SizedBox(height: 8),
        Text(
          'Score ${data.correct}/${data.total}',
          style: theme.textTheme.titleMedium?.copyWith(
            fontWeight: FontWeight.w700,
            color: AppTheme.primaryGreen,
          ),
        ),
        const SizedBox(height: 16),
        for (var i = 0; i < data.answers.length; i++)
          _AnswerCard(number: i + 1, answer: data.answers[i]),
        const SizedBox(height: 32),
      ],
    );
  }
}

class _AnswerCard extends StatelessWidget {
  final int number;
  final McqStudentAnswer answer;

  const _AnswerCard({required this.number, required this.answer});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final right = answer.isCorrect;
    final color = right ? AppTheme.successGreen : AppTheme.errorRed;

    return Container(
      margin: const EdgeInsets.only(bottom: 12),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppTheme.cardBackground,
        borderRadius: BorderRadius.circular(AppTheme.radiusLG),
        border: Border.all(color: color),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(right ? Icons.check_circle : Icons.cancel, color: color),
              const SizedBox(width: 8),
              Text(
                'Question $number: ${right ? 'Right' : 'Wrong'}',
                style: theme.textTheme.labelLarge?.copyWith(
                  color: color,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ],
          ),
          if (answer.questionText != null) ...[
            const SizedBox(height: 8),
            Text(
              answer.questionText!,
              style: theme.textTheme.titleSmall?.copyWith(
                fontWeight: FontWeight.w600,
              ),
            ),
          ],
          const SizedBox(height: 8),
          _AnswerLine(label: 'Student answered', text: answer.selectedText),
          const SizedBox(height: 4),
          _AnswerLine(label: 'Correct answer', text: answer.correctText),
        ],
      ),
    );
  }
}

class _AnswerLine extends StatelessWidget {
  final String label;
  final String? text;

  const _AnswerLine({required this.label, required this.text});

  @override
  Widget build(BuildContext context) {
    return Text.rich(
      TextSpan(
        children: [
          TextSpan(
            text: '$label: ',
            style: const TextStyle(color: AppTheme.mediumText),
          ),
          TextSpan(
            text: text ?? 'No answer',
            style: const TextStyle(fontWeight: FontWeight.w600),
          ),
        ],
      ),
    );
  }
}
