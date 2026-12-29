import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition.dart';
import '../models/competition_run.dart';
import '../models/quiz_admin.dart';
import '../providers/competition_provider.dart';
import '../repositories/competition_repository.dart';
import 'quiz_winners_reveal_screen.dart';

/// Runs one quiz of our own: live or testing, the numbers, who is left out of
/// the draw, and the winners. The server decides what is allowed and says why
/// not.
class CompetitionRunScreen extends ConsumerStatefulWidget {
  const CompetitionRunScreen({super.key, required this.quiz});

  final Competition quiz;

  @override
  ConsumerState<CompetitionRunScreen> createState() =>
      _CompetitionRunScreenState();
}

class _CompetitionRunScreenState extends ConsumerState<CompetitionRunScreen> {
  CompetitionRun? _run;
  Object? _loadError;
  String? _failure;
  bool _running = false;
  final _number = TextEditingController();

  CompetitionRepository get _repository =>
      ref.read(competitionRepositoryProvider);

  int get _id => widget.quiz.id;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _number.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    setState(() => _loadError = null);
    try {
      final run = await _repository.run(_id);
      if (mounted) setState(() => _run = run);
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  /// Does [action] and shows the report it answers, or why it was refused.
  Future<void> _do(Future<CompetitionRun> Function() action) async {
    setState(() {
      _running = true;
      _failure = null;
    });
    try {
      final run = await action();
      if (!mounted) return;
      _run = run;
    } catch (e) {
      if (!mounted) return;
      _failure = userMessage(e);
    }
    setState(() => _running = false);
  }

  Future<void> _ask(
    String title,
    String text,
    Future<CompetitionRun> Function() action,
  ) async {
    final sure = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(title),
        content: Text(text),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            key: const Key('run-confirm'),
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Yes'),
          ),
        ],
      ),
    );
    if (sure == true && mounted) await _do(action);
  }

  Widget _button(String key, String label, VoidCallback onPressed) =>
      OutlinedButton(
        key: Key(key),
        onPressed: _running ? null : onPressed,
        child: Text(label),
      );

  Widget _heading(String text) => Padding(
    padding: const EdgeInsets.only(top: 16, bottom: 8),
    child: Text(text, style: Theme.of(context).textTheme.titleMedium),
  );

  List<Widget> _state(CompetitionRun run) => [
    Text(
      run.state == liveState
          ? 'This quiz is live.'
          : 'This quiz is in testing.',
    ),
    const SizedBox(height: 8),
    Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        if (run.state == testingState) ...[
          _button(
            'run-make-live',
            'Make live',
            () => _ask(
              'Make this quiz live?',
              'Members will see it, and the first time it goes live all '
                  'members get a notification.',
              () => _repository.setState(_id, liveState, run.version),
            ),
          ),
          _button('run-try', 'Try it', () async {
            await context.push('/quiz/$_id/1');
            if (mounted) await _load();
          }),
        ],
        if (run.state == liveState)
          _button(
            'run-back',
            'Back to testing',
            () =>
                _do(() => _repository.setState(_id, testingState, run.version)),
          ),
        if (run.canReset)
          _button(
            'run-clear',
            'Clear test entries',
            () => _ask(
              'Clear the test entries?',
              'The test entries and test winners of this quiz are deleted.',
              () => _repository.clearTestEntries(_id),
            ),
          ),
        _button('run-refresh', 'Refresh', _load),
      ],
    ),
    const SizedBox(height: 8),
    Text(
      'Entries: ${run.entries}, passed: ${run.passed}, can win: ${run.canWin}',
      key: const Key('run-numbers'),
    ),
    if (_failure case final failure?)
      Text(failure, key: const Key('run-failure')),
  ];

  List<Widget> _leftOut(CompetitionRun run) => [
    _heading('Left out of the draw'),
    if (run.leftOut.isEmpty) const Text('Nobody.'),
    for (final member in run.leftOut)
      ListTile(
        contentPadding: EdgeInsets.zero,
        title: Text(
          '${member.name} (${member.token}): '
          '${member.reason == 'recent_winner' ? 'won recently' : 'added by hand'}',
        ),
        trailing: TextButton(
          key: Key('run-allow-${member.token}'),
          onPressed: _running
              ? null
              : () => _do(
                  () => _repository.leftOut(_id, member.token, out: false),
                ),
          child: const Text('Allow'),
        ),
      ),
    Row(
      children: [
        Expanded(
          child: TextField(
            key: const Key('run-leave-number'),
            controller: _number,
            keyboardType: TextInputType.number,
            decoration: const InputDecoration(labelText: 'Member number'),
          ),
        ),
        const SizedBox(width: 8),
        _button('run-leave-add', 'Leave out', () {
          final token = int.tryParse(_number.text.trim());
          if (token == null || token <= 0) {
            setState(() => _failure = 'Type a member number.');
            return;
          }
          _number.clear();
          _do(() => _repository.leftOut(_id, token, out: true));
        }),
      ],
    ),
  ];

  List<Widget> _winners(CompetitionRun run) => [
    _heading('Winners'),
    if (!run.drawOffered)
      const Text('Winners can be drawn once the quiz has ended.'),
    Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        if (run.drawOffered)
          _button(
            'run-draw',
            'Draw winners',
            () => _do(() => _repository.draw(_id, again: false)),
          ),
        if (run.drawOffered && run.hasWinners)
          _button(
            'run-draw-again',
            'Draw again',
            () => _ask(
              'Draw again?',
              'All winners of this quiz are replaced.',
              () => _repository.draw(_id, again: true),
            ),
          ),
        if (run.hasWinners)
          _button('run-show', 'Show winners', () => _show(run)),
      ],
    ),
    if (run.message case final message?)
      Text(message, key: const Key('run-message')),
    if (run.noLongerPass > 0)
      Text(
        run.noLongerPass == 1
            ? '1 winner no longer passes.'
            : '${run.noLongerPass} winners no longer pass.',
      ),
    for (final prize in run.prizes) ...[
      const SizedBox(height: 8),
      Text('${prize.label}: ${prize.winners.length} of ${prize.count} drawn'),
      for (final winner in prize.winners)
        Text(
          '${winner.name}, ${winner.city} (${winner.token})'
          '${winner.passes ? '' : ', no longer passes'}',
        ),
    ],
  ];

  void _show(CompetitionRun run) {
    Navigator.of(context, rootNavigator: true).push(
      MaterialPageRoute<void>(
        builder: (_) => QuizWinnersRevealScreen(
          quizTitle: widget.quiz.title,
          heading: 'Winners',
          colors: ownQuizColors,
          frameUrl: widget.quiz.winnersFrameUrl,
          winners: [
            for (final prize in run.prizes)
              for (final winner in prize.winners)
                QuizWinner(
                  prize: prize.prize,
                  label: prize.label,
                  rank: winner.place,
                  token: winner.token,
                  name: winner.name,
                  city: winner.city,
                  known: true,
                ),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final run = _run;
    final Widget body;
    if (_loadError case final error?) {
      body = AppErrorView(error: error, onRetry: _load);
    } else if (run == null) {
      body = const Center(child: CircularProgressIndicator());
    } else {
      body = SingleChildScrollView(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [..._state(run), ..._leftOut(run), ..._winners(run)],
        ),
      );
    }
    return Scaffold(
      appBar: AppBar(title: const Text('Run this quiz')),
      body: ReadingWidth(child: body),
    );
  }
}
