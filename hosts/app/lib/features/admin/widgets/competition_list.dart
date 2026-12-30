import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition.dart';
import '../models/india_time.dart';
import '../providers/competition_provider.dart';
import '../screens/competition_edit_screen.dart';
import '../screens/competition_themes_screen.dart';

/// The quizzes on our own platform on the Quiz admin screen: the list, a new
/// Grand or Mega quiz, and a copy of an earlier one. In testing, only quiz
/// admins see them; a live one is on every member's Home.
class CompetitionList extends ConsumerStatefulWidget {
  const CompetitionList({super.key});

  @override
  ConsumerState<CompetitionList> createState() => _CompetitionListState();
}

class _CompetitionListState extends ConsumerState<CompetitionList> {
  int _pages = 1;
  bool _running = false;
  String? _failure;

  /// Opens the quiz [make] answers, and reloads the list on the way back.
  Future<void> _open(Future<int> Function() make) async {
    setState(() {
      _running = true;
      _failure = null;
    });
    try {
      final id = await make();
      if (!mounted) return;
      await Navigator.of(context, rootNavigator: true).push(
        MaterialPageRoute<void>(builder: (_) => CompetitionEditScreen(id: id)),
      );
    } catch (e) {
      if (mounted) setState(() => _failure = userMessage(e));
    }
    if (!mounted) return;
    ref.invalidate(competitionListProvider);
    setState(() => _running = false);
  }

  void _new(String kind) => _open(
    () async => (await ref.read(competitionRepositoryProvider).create(kind)).id,
  );

  void _copy(int id) => _open(
    () async => (await ref.read(competitionRepositoryProvider).copy(id)).id,
  );

  Widget _tile(CompetitionSummary quiz) {
    final ends = indiaText(quiz.endsAt);
    return ListTile(
      contentPadding: EdgeInsets.zero,
      title: Text(quiz.title.isEmpty ? 'Untitled quiz' : quiz.title),
      subtitle: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            [
              competitionKindName(quiz.kind),
              quiz.state == liveState ? 'Live' : 'In testing',
              if (ends.isNotEmpty) 'Ends $ends India time',
            ].join(', '),
          ),
          if (quiz.warning case final warning?)
            Text(
              warning,
              style: TextStyle(color: Theme.of(context).colorScheme.error),
            ),
        ],
      ),
      trailing: IconButton(
        tooltip: 'Copy',
        icon: const Icon(Icons.copy),
        onPressed: _running ? null : () => _copy(quiz.id),
      ),
      onTap: _running ? null : () => _open(() async => quiz.id),
    );
  }

  Widget _newButton(String kind) => OutlinedButton.icon(
    key: Key('competition-new-$kind'),
    icon: const Icon(Icons.add),
    label: Text('New ${competitionKindName(kind)} quiz'),
    onPressed: _running ? null : () => _new(kind),
  );

  @override
  Widget build(BuildContext context) {
    final list = ref.watch(competitionListProvider(_pages));
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          'Quizzes on our own platform',
          style: Theme.of(context).textTheme.titleMedium,
        ),
        const SizedBox(height: 8),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            _newButton(grandKind),
            _newButton(megaKind),
            OutlinedButton(
              key: const Key('competition-themes'),
              onPressed: () => Navigator.of(context, rootNavigator: true).push(
                MaterialPageRoute<void>(
                  builder: (_) => const CompetitionThemesScreen(),
                ),
              ),
              child: const Text('Themes'),
            ),
          ],
        ),
        if (_failure case final failure?) Text(failure),
        ...list.when(
          skipLoadingOnReload: true,
          loading: () => const [LinearProgressIndicator()],
          error: (e, _) => [
            AppErrorView(
              error: e,
              compact: true,
              onRetry: () => ref.invalidate(competitionListProvider),
            ),
          ],
          data: (page) => [
            for (final quiz in page.items) _tile(quiz),
            if (page.hasNext)
              TextButton(
                key: const Key('competition-more'),
                onPressed: () => setState(() => _pages++),
                child: const Text('Show older quizzes'),
              ),
          ],
        ),
        const Divider(),
      ],
    );
  }
}
