import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition_quiz.dart';
import '../repositories/competition_quiz_repository.dart';
import '../widgets/quiz_banner_picture.dart';
import '../widgets/quiz_home_button.dart';

/// The published winners of one quiz of our own, `/quiz/{id}/winners`. Public:
/// a signed-out visitor reads them.
class CompetitionWinnersScreen extends ConsumerStatefulWidget {
  const CompetitionWinnersScreen({super.key, required this.id});

  final int id;

  @override
  ConsumerState<CompetitionWinnersScreen> createState() =>
      _CompetitionWinnersScreenState();
}

class _CompetitionWinnersScreenState
    extends ConsumerState<CompetitionWinnersScreen> {
  late Future<QuizWinnersPage> _page = _read();

  Future<QuizWinnersPage> _read() =>
      ref.read(competitionQuizRepositoryProvider).winners(widget.id);

  List<Widget> _group(String heading, List<PublicWinner> winners) => [
    const SizedBox(height: 16),
    Text(heading, style: Theme.of(context).textTheme.titleMedium),
    for (final winner in winners)
      Padding(
        padding: const EdgeInsets.only(top: 6),
        child: Text('${winner.name}, ${winner.city}'),
      ),
  ];

  Widget _body(QuizWinnersPage page) => ListView(
    padding: const EdgeInsets.all(16),
    children: [
      if (page.bannerUrl case final banner?)
        Padding(
          key: const Key('quiz-banner-picture'),
          padding: const EdgeInsets.only(bottom: 8),
          child: QuizBannerPicture(path: banner),
        ),
      Text(page.title, style: Theme.of(context).textTheme.headlineSmall),
      if (page.isEmpty) ...[
        const SizedBox(height: 8),
        const Text('The winners have not been announced yet.'),
      ],
      if (page.megaWinner case final winner?)
        ..._group('Mega winner', [winner]),
      if (page.studentWinner case final winner?)
        ..._group('TSR student winner', [winner]),
      for (final group in page.groups) ..._group(group.heading, group.winners),
    ],
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      leading: quizHomeButton(context),
      title: const Text('Quiz winners'),
    ),
    body: ReadingWidth(
      child: FutureBuilder<QuizWinnersPage>(
        future: _page,
        builder: (context, snapshot) {
          if (snapshot.error case final error?) {
            return AppErrorView(
              error: error,
              onRetry: () => setState(() => _page = _read()),
            );
          }
          final page = snapshot.data;
          return page == null
              ? const Center(child: CircularProgressIndicator())
              : _body(page);
        },
      ),
    ),
  );
}
