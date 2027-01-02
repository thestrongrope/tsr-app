import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/layout/reading_width.dart';
import '../../../core/utils/api_datetime.dart';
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
  const CompetitionRunScreen({
    super.key,
    required this.quiz,
    required this.framePath,
  });

  final Competition quiz;

  /// The quiz's winners frame on the API, as it is now.
  final String? framePath;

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
  final _invitee = TextEditingController();

  /// What the last search for a member to invite found; null before one.
  List<CompetitionMember>? _found;
  String? _searchFailure;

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
    _invitee.dispose();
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
                  'members get a notification.'
                  '${run.invited.isEmpty ? '' : _answersKnown}',
              () => _repository.setState(_id, liveState, run.version),
            ),
          ),
          _button('run-try', 'Try it', () async {
            await context.push(
              widget.quiz.isMega ? '/quiz/$_id' : '/quiz/$_id/1',
            );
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
        if (run.entriesClosed)
          _button(
            'run-open',
            'Open entries again',
            () => _ask(
              'Open entries again?',
              '${_entered(run)} Members can answer again'
                  '${run.hasWinners ? '; the winners already drawn stay.' : '.'}',
              () =>
                  _repository.setEntries(_id, open: true, version: run.version),
            ),
          )
        else
          _button(
            'run-close',
            'Close all entries',
            () => _ask(
              'Close all entries?',
              '${_entered(run)} Nobody else can answer until you open '
                  'entries again.',
              () => _repository.setEntries(
                _id,
                open: false,
                version: run.version,
              ),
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
    if (run.entriesClosed)
      const Text('Entries are closed.', key: Key('run-closed')),
    for (final warning in run.warnings)
      Text(
        warning,
        style: TextStyle(color: Theme.of(context).colorScheme.error),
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

  Future<void> _findInvitee() async {
    final term = _invitee.text.trim();
    // The server searches no single letter; "nobody found" would be wrong.
    final tooShort = term.length < 2 && int.tryParse(term) == null;
    setState(() {
      _found = null;
      _searchFailure = tooShort
          ? 'Type at least two letters of the name, or the whole number.'
          : null;
    });
    if (tooShort) return;
    try {
      final found = await _repository.searchMembers(term);
      if (mounted) setState(() => _found = found);
    } catch (e) {
      if (mounted) setState(() => _searchFailure = userMessage(e));
    }
  }

  /// Who may try the quiz while it is in testing.
  List<Widget> _invited(CompetitionRun run) {
    final invited = {for (final member in run.invited) member.token};
    return [
      _heading('Invited to try it'),
      if (run.invited.isEmpty) const Text('Nobody.'),
      for (final member in run.invited)
        _member(
          member,
          'run-uninvite-${member.token}',
          'Take off',
          invited: false,
        ),
      TextField(
        key: const Key('run-invite-search'),
        controller: _invitee,
        textInputAction: TextInputAction.search,
        onSubmitted: (_) => _findInvitee(),
        decoration: InputDecoration(
          labelText: 'Name or member number',
          suffixIcon: IconButton(
            key: const Key('run-invite-find'),
            icon: const Icon(Icons.search),
            tooltip: 'Search',
            onPressed: _findInvitee,
          ),
        ),
      ),
      if (_searchFailure case final failure?) Text(failure),
      if (_found?.isEmpty ?? false)
        const Text('No member with an account was found.'),
      for (final member in _found ?? const <CompetitionMember>[])
        if (!invited.contains(member.token))
          _member(
            member,
            'run-invite-${member.token}',
            'Invite',
            invited: true,
          ),
      const Text(
        'Each person invited gets one alert. Nobody else sees this quiz.',
      ),
    ];
  }

  Widget _member(
    CompetitionMember member,
    String key,
    String action, {
    required bool invited,
  }) => ListTile(
    contentPadding: EdgeInsets.zero,
    title: Text('${member.name} (${member.token})'),
    trailing: TextButton(
      key: Key(key),
      onPressed: _running
          ? null
          : () => _do(
              () => _repository.invite(_id, member.token, invited: invited),
            ),
      child: Text(action),
    ),
  );

  static const _answersKnown =
      ' The invited members may have seen the answers: change the questions '
      'first.';

  static String _entered(CompetitionRun run) => run.entries == 1
      ? '1 entry has been made.'
      : '${run.entries} entries have been made.';

  /// A winner whose account is deleted keeps only the number.
  static String _name(CompetitionWinner winner) =>
      winner.name.isEmpty ? 'Deleted account' : winner.name;

  static String _line(CompetitionWinner winner) {
    final who = winner.name.isEmpty && winner.city.isEmpty
        ? 'Deleted account (${winner.token})'
        : '${_name(winner)}, ${winner.city} (${winner.token})';
    return '$who${winner.passes ? '' : ', no longer passes'}';
  }

  /// Publishing the drawn winners, and the page they are then on.
  List<Widget> _publishing(CompetitionRun run) {
    final drawn = [
      for (final prize in run.prizes) ...prize.winners,
      for (final episode in run.episodes) ...episode.winners,
      ?run.mega,
      ?run.megaStudent,
    ].length;
    final waiting = run.unpublished;
    return [
      if (drawn > 0) ...[
        _heading('Winners page'),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            if (waiting > 0)
              _button(
                'run-publish',
                'Publish winners',
                () => _ask(
                  'Publish winners?',
                  'Publish $waiting ${waiting == 1 ? 'winner' : 'winners'}? '
                      'Everyone can see their names and cities.',
                  () => _repository.publish(_id, run.latestWinner),
                ),
              ),
            if (drawn > waiting)
              _button(
                'run-winners-page',
                'See the winners page',
                () => context.push('/quiz/$_id/winners'),
              ),
          ],
        ),
      ],
    ];
  }

  List<Widget> _message(CompetitionRun run) => [
    if (run.message case final message?)
      Text(message, key: const Key('run-message')),
    if (run.noLongerPass > 0)
      Text(
        run.noLongerPass == 1
            ? '1 winner no longer passes.'
            : '${run.noLongerPass} winners no longer pass.',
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
          _button(
            'run-show',
            'Show winners',
            () => _reveal('Winners', [
              for (final prize in run.prizes)
                for (final winner in prize.winners)
                  _revealed(prize.prize, prize.label, winner),
            ]),
          ),
      ],
    ),
    ..._message(run),
    for (final prize in run.prizes) ...[
      const SizedBox(height: 8),
      Text('${prize.label}: ${prize.winners.length} of ${prize.count} drawn'),
      for (final winner in prize.winners) Text(_line(winner)),
    ],
  ];

  /// How many have passed each episode that has no winner yet, as the daily
  /// draw's question says it: members can still answer.
  static String _passedSoFar(CompetitionRun run) {
    final waiting = [
      for (final episode in run.episodes)
        if (episode.winners.isEmpty && episode.entries > 0)
          'Episode ${episode.number}: ${episode.passed} passed so far.',
    ];
    return [
      ...waiting,
      'Winners are drawn among those who have passed by now; winners already '
          'drawn stay.',
    ].join(' ');
  }

  List<Widget> _episodes(CompetitionRun run) => [
    _heading('Episodes'),
    if (run.shortage case final shortage?)
      Text(shortage, key: const Key('run-shortage')),
    Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        if (run.drawOffered)
          _button(
            'run-draw',
            'Draw daily winners',
            () => _ask(
              'Draw daily winners?',
              _passedSoFar(run),
              () => _repository.draw(_id, again: false),
            ),
          ),
        if (run.againEpisode case final episode?)
          _button(
            'run-draw-again',
            'Draw episode $episode again',
            () => _ask(
              'Draw episode $episode again?',
              'The winners of episode $episode are replaced.',
              () => _repository.draw(_id, again: true),
            ),
          ),
      ],
    ),
    for (final episode in run.episodes) ...[
      const SizedBox(height: 8),
      Text(
        'Episode ${episode.number}: '
        '${episode.questions == 1 ? '1 question' : '${episode.questions} questions'}, '
        '${episode.entries == 1 ? '1 entry' : '${episode.entries} entries'}, '
        '${episode.passed} passed',
      ),
      for (final winner in episode.winners) Text(_line(winner)),
      if (episode.winners.isNotEmpty)
        _button(
          'run-show-episode-${episode.number}',
          'Show winners',
          () => _reveal('Episode ${episode.number} winners', [
            for (final winner in episode.winners) _revealed(1, 'Daily', winner),
          ]),
        ),
    ],
  ];

  static String _readableIndiaTime(DateTime time) => DateFormat(
    "d MMMM yyyy 'at' h:mm a",
  ).format(time.toUtc().add(const Duration(hours: 5, minutes: 30)));

  /// The question before an overall draw, which is made once.
  String _overallQuestion(CompetitionRun run) {
    final ends = parseApiDateTime(widget.quiz.endsAt);
    final answering =
        !run.entriesClosed && ends != null && DateTime.now().isBefore(ends);
    return [
      if (answering)
        'Members can still answer until ${_readableIndiaTime(ends)} '
            '(India time), and those who pass later would miss this draw.',
      'This winner is drawn once and cannot be drawn again.',
    ].join(' ');
  }

  Widget _overallButton(
    CompetitionRun run,
    String key,
    String label,
    String kind,
  ) => _button(
    key,
    label,
    () => _ask(
      '$label?',
      _overallQuestion(run),
      () => _repository.draw(_id, again: false, kind: kind),
    ),
  );

  List<Widget> _overall(CompetitionRun run) => [
    _heading('Overall winners'),
    if (!run.overallOffered)
      const Text('They can be drawn once every episode has winners.'),
    Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        if (run.overallOffered && run.mega == null)
          _overallButton(run, 'run-draw-mega', 'Draw the Mega winner', 'mega'),
        if (run.overallOffered && run.megaStudent == null)
          _overallButton(
            run,
            'run-draw-student',
            'Draw the TSR student winner',
            'mega_student',
          ),
        if (run.mega != null || run.megaStudent != null)
          _button(
            'run-show-overall',
            'Show the overall winners',
            () => _reveal('Overall winners', [
              if (run.mega case final winner?) _revealed(1, 'Mega', winner),
              if (run.megaStudent case final winner?)
                _revealed(2, 'TSR Student', winner),
            ]),
          ),
      ],
    ),
    ..._message(run),
    if (run.mega case final winner?) Text('Mega winner: ${_line(winner)}'),
    if (run.megaStudent case final winner?)
      Text('TSR student winner: ${_line(winner)}'),
  ];

  static QuizWinner _revealed(
    int prize,
    String label,
    CompetitionWinner winner,
  ) => QuizWinner(
    prize: prize,
    label: label,
    rank: winner.place,
    token: winner.token,
    name: _name(winner),
    city: winner.city,
    known: true,
  );

  void _reveal(String heading, List<QuizWinner> winners) {
    Navigator.of(context, rootNavigator: true).push(
      MaterialPageRoute<void>(
        builder: (_) => QuizWinnersRevealScreen(
          quizTitle: widget.quiz.title,
          heading: heading,
          colors: ownQuizColors,
          frameUrl: widget.framePath == null
              ? null
              : '${AppConstants.baseUrl}${widget.framePath}',
          winners: winners,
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
          children: [
            ..._state(run),
            if (run.state == testingState) ..._invited(run),
            ..._leftOut(run),
            if (widget.quiz.isMega) ...[
              ..._episodes(run),
              ..._overall(run),
            ] else
              ..._winners(run),
            ..._publishing(run),
          ],
        ),
      );
    }
    return Scaffold(
      appBar: AppBar(title: const Text('Run this quiz')),
      body: ReadingWidth(child: body),
    );
  }
}
