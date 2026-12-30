import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/api_datetime.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition_quiz.dart';
import '../repositories/competition_quiz_repository.dart';
import '../widgets/quiz_banner_picture.dart';
import '../widgets/quiz_home_button.dart';
import '../widgets/quiz_winners_link.dart';

/// The episodes of a quiz of our own, `/quiz/{id}`: how many the member has
/// passed and which can be answered. A Grand quiz has one episode, which opens
/// straight away.
class CompetitionOverviewScreen extends ConsumerStatefulWidget {
  const CompetitionOverviewScreen({super.key, required this.id});

  final int id;

  @override
  ConsumerState<CompetitionOverviewScreen> createState() =>
      _CompetitionOverviewScreenState();
}

class _CompetitionOverviewScreenState
    extends ConsumerState<CompetitionOverviewScreen> {
  QuizOverview? _overview;
  Object? _loadError;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() => _loadError = null);
    try {
      final overview = await ref
          .read(competitionQuizRepositoryProvider)
          .overview(widget.id);
      if (!mounted) return;
      if (overview.kind == 'grand') {
        context.pushReplacement('/quiz/${widget.id}/1');
        return;
      }
      setState(() => _overview = overview);
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  Future<void> _open(int episode) async {
    await context.push('/quiz/${widget.id}/$episode');
    if (mounted) await _load();
  }

  /// "2 January at 9:00 PM", on the India clock.
  static String _when(String? value) {
    final time = parseApiDateTime(value);
    if (time == null) return '';
    return DateFormat(
      "d MMMM 'at' h:mm a",
    ).format(time.toUtc().add(const Duration(hours: 5, minutes: 30)));
  }

  static String _state(QuizOverviewEpisode episode) => switch (episode.state) {
    'upcoming' => 'Opens on ${_when(episode.startsAt)} (India time)',
    'not_ready' => 'The questions of this episode are not ready yet.',
    'open' => 'Open: answer it now',
    'entered' =>
      'You scored ${episode.correct} out of ${episode.questions}: '
          '${episode.passed! ? 'passed' : 'not passed'}',
    'excluded' => 'You cannot enter this quiz.',
    _ => 'Closed',
  };

  Widget _tile(QuizOverviewEpisode episode) {
    final opens = episode.state == 'open' || episode.state == 'entered';
    return Card(
      child: ListTile(
        key: Key('quiz-episode-${episode.number}'),
        title: Text('Episode ${episode.number}'),
        subtitle: Text(_state(episode)),
        trailing: opens ? const Icon(Icons.chevron_right) : null,
        onTap: opens ? () => _open(episode.number) : null,
      ),
    );
  }

  static String _progress(QuizOverview overview) {
    final needed = overview.minimum!;
    return 'You have passed ${overview.passed} of '
        '${overview.episodes.length} episodes. '
        '$needed ${needed == 1 ? 'is' : 'are'} needed for the overall prizes.';
  }

  Widget _body(QuizOverview overview) => SingleChildScrollView(
    padding: const EdgeInsets.all(16),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (overview.bannerUrl case final banner?)
          Padding(
            key: const Key('quiz-banner-picture'),
            padding: const EdgeInsets.only(bottom: 8),
            child: QuizBannerPicture(path: banner),
          ),
        Text(overview.title, style: Theme.of(context).textTheme.headlineSmall),
        const SizedBox(height: 8),
        if (overview.minimum != null)
          Text(_progress(overview), key: const Key('quiz-progress')),
        TextButton(
          key: const Key('quiz-rules'),
          onPressed: () => context.push('/quiz/${widget.id}/rules'),
          child: const Text('Read the rules'),
        ),
        if (overview.winnersPublished) QuizWinnersLink(id: widget.id),
        if (overview.reason case final reason?)
          Text(reason, key: const Key('quiz-reason')),
        for (final episode in overview.episodes) _tile(episode),
      ],
    ),
  );

  @override
  Widget build(BuildContext context) {
    final overview = _overview;
    final Widget body;
    if (_loadError case final error?) {
      body = AppErrorView(error: error, onRetry: _load);
    } else if (overview == null) {
      body = const Center(child: CircularProgressIndicator());
    } else {
      body = _body(overview);
    }
    return Scaffold(
      appBar: AppBar(
        leading: quizHomeButton(context),
        title: const Text('Quiz'),
      ),
      body: ReadingWidth(child: body),
    );
  }
}
