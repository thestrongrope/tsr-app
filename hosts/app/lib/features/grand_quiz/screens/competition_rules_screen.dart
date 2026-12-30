import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition_quiz.dart';
import '../repositories/competition_quiz_repository.dart';
import '../widgets/quiz_banner_picture.dart';
import '../widgets/quiz_home_button.dart';

/// The rules of one quiz of our own. Public: a signed-out visitor reads them.
class CompetitionRulesScreen extends ConsumerStatefulWidget {
  const CompetitionRulesScreen({super.key, required this.id});

  final int id;

  @override
  ConsumerState<CompetitionRulesScreen> createState() =>
      _CompetitionRulesScreenState();
}

class _CompetitionRulesScreenState
    extends ConsumerState<CompetitionRulesScreen> {
  late Future<QuizRules> _rules = _read();

  Future<QuizRules> _read() =>
      ref.read(competitionQuizRepositoryProvider).rules(widget.id);

  Widget _body(QuizRules rules) {
    final text = Theme.of(context).textTheme;
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        if (rules.bannerUrl case final banner?)
          Padding(
            key: const Key('quiz-banner-picture'),
            padding: const EdgeInsets.only(bottom: 8),
            child: QuizBannerPicture(path: banner),
          ),
        Text(rules.title, style: text.headlineSmall),
        const SizedBox(height: 8),
        Text(rules.intro),
        for (final section in rules.sections) ...[
          const SizedBox(height: 16),
          Text(section.heading, style: text.titleMedium),
          for (final line in section.lines)
            Padding(padding: const EdgeInsets.only(top: 6), child: Text(line)),
        ],
        if (rules.addedText.isNotEmpty) ...[
          const SizedBox(height: 16),
          Text(rules.addedText),
        ],
      ],
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      leading: quizHomeButton(context),
      title: const Text('Quiz rules'),
    ),
    body: ReadingWidth(
      child: FutureBuilder<QuizRules>(
        future: _rules,
        builder: (context, snapshot) {
          if (snapshot.error case final error?) {
            return AppErrorView(
              error: error,
              onRetry: () => setState(() => _rules = _read()),
            );
          }
          final rules = snapshot.data;
          return rules == null
              ? const Center(child: CircularProgressIndicator())
              : _body(rules);
        },
      ),
    ),
  );
}
