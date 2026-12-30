import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/api_datetime.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition_quiz.dart';
import '../repositories/competition_quiz_repository.dart';
import '../widgets/quiz_banner_picture.dart';
import '../widgets/quiz_home_button.dart';
import '../widgets/quiz_winners_link.dart';

/// One episode of a quiz of our own, `/quiz/{id}/{episode}`: a first screen,
/// then every question on one page, and the result once sent.
class CompetitionQuizScreen extends ConsumerStatefulWidget {
  const CompetitionQuizScreen({
    super.key,
    required this.id,
    required this.episode,
  });

  final int id;
  final int episode;

  @override
  ConsumerState<CompetitionQuizScreen> createState() =>
      _CompetitionQuizScreenState();
}

class _CompetitionQuizScreenState extends ConsumerState<CompetitionQuizScreen> {
  /// How often the end of the quiz is read again while answering.
  static const _rereadEvery = 30;

  QuizEpisodeView? _view;
  Object? _loadError;
  String? _message;
  bool _started = false;
  bool _sending = false;
  bool _failed = false;

  /// True while a quiz admin has closed all entries of the quiz being answered.
  bool _closed = false;

  /// The chosen option (from 1) by question id. Kept when a send fails.
  final _answers = <int, int>{};

  /// Time to the end by the server's clock, counted down here.
  Duration _left = Duration.zero;
  int _sinceRead = 0;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  CompetitionQuizRepository get _repository =>
      ref.read(competitionQuizRepositoryProvider);

  Future<void> _load() async {
    setState(() => _loadError = null);
    try {
      final view = await _repository.episode(widget.id, widget.episode);
      if (mounted) setState(() => _show(view));
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  void _show(QuizEpisodeView view) {
    _view = view;
    _sinceRead = 0;
    final end = parseApiDateTime(view.endsAt);
    final now = parseApiDateTime(view.serverTime);
    _left = end == null || now == null ? Duration.zero : end.difference(now);
    if (view.state == 'entered') _timer?.cancel();
  }

  void _start() {
    setState(() => _started = true);
    _timer = Timer.periodic(const Duration(seconds: 1), (_) => _tick());
  }

  void _tick() {
    final running = _left > Duration.zero;
    setState(() {
      if (running) _left -= const Duration(seconds: 1);
    });
    _sinceRead++;
    final justEnded = running && _left <= Duration.zero;
    if (justEnded || _sinceRead >= _rereadEvery) _reread();
  }

  /// The end can be moved while a member answers. The questions and answers on
  /// screen stay; a failed read changes nothing, the send still decides.
  Future<void> _reread() async {
    _sinceRead = 0;
    final QuizEpisodeView read;
    try {
      read = await _repository.episode(widget.id, widget.episode);
    } catch (e) {
      debugPrint('Quiz end not read again: ${userMessage(e)}');
      return;
    }
    if (!mounted || _view?.state != 'open') return;
    setState(() {
      final open = _view!;
      // A refusal to send is stale once the end has been moved.
      if (read.endsAt != open.endsAt) _message = null;
      _show(read);
      _closed = read.state == 'closed' && _left > Duration.zero;
      if (read.state != 'entered') {
        _view = QuizEpisodeView(
          title: read.title,
          state: open.state,
          serverTime: read.serverTime,
          startsAt: read.startsAt,
          endsAt: read.endsAt,
          reason: read.reason,
          questions: read.questions.isEmpty ? open.questions : read.questions,
          bannerUrl: read.bannerUrl,
          kind: read.kind,
          winnersPublished: read.winnersPublished,
        );
      }
    });
  }

  Future<void> _send(QuizEpisodeView view) async {
    final unanswered = view.questions
        .where((q) => !_answers.containsKey(q.id))
        .length;
    if (unanswered > 0 && !await _sendAnyway(unanswered)) return;
    if (!mounted) return;
    setState(() {
      _sending = true;
      _message = null;
    });
    try {
      final entered = await _repository.enter(
        widget.id,
        widget.episode,
        _answers,
      );
      if (!mounted) return;
      setState(() {
        _show(entered);
        _sending = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _sending = false;
        _failed = true;
        _message = userMessage(e);
      });
    }
  }

  Future<bool> _sendAnyway(int unanswered) async =>
      await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          title: const Text('Send your answers?'),
          content: Text(
            unanswered == 1
                ? '1 question has no answer. It counts as wrong.'
                : '$unanswered questions have no answer. They count as wrong.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: const Text('Go back'),
            ),
            FilledButton(
              key: const Key('quiz-send-confirm'),
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Send'),
            ),
          ],
        ),
      ) ??
      false;

  /// "2 January 2027 at 9:00 PM", on the India clock as the rules say it.
  static String _when(String? value) {
    final time = parseApiDateTime(value);
    if (time == null) return '';
    return DateFormat(
      "d MMMM yyyy 'at' h:mm a",
    ).format(time.toUtc().add(const Duration(hours: 5, minutes: 30)));
  }

  static String _duration(Duration left) {
    if (left.inHours > 0) {
      return '${left.inHours} h ${left.inMinutes % 60} min';
    }
    if (left.inMinutes > 0) {
      return '${left.inMinutes} min ${left.inSeconds % 60} s';
    }
    return '${left.inSeconds} s';
  }

  List<Widget> _intro(QuizEpisodeView view) => [
    if (view.endsAt != null && view.state != 'closed')
      Text('Closes on ${_when(view.endsAt)} (India time).'),
    TextButton(
      key: const Key('quiz-rules'),
      onPressed: () => context.push('/quiz/${widget.id}/rules'),
      child: const Text('Read the rules'),
    ),
    if (view.reason case final reason?)
      Text(reason, key: const Key('quiz-reason')),
    if (view.state == 'upcoming') const Text('This quiz has not opened yet.'),
    if (view.state == 'upcoming' && view.startsAt != null)
      Text('It starts on ${_when(view.startsAt)} (India time).'),
    if (view.state == 'closed') const Text('This quiz has closed.'),
    if (view.state == 'not_ready')
      const Text('The questions of this episode are not ready yet.'),
    const SizedBox(height: 12),
    if (view.state == 'open')
      FilledButton(
        key: const Key('quiz-start'),
        onPressed: _start,
        child: const Text('Start'),
      ),
  ];

  Widget _question(int number, QuizQuestionView question) => Card(
    child: Padding(
      padding: const EdgeInsets.all(12),
      child: RadioGroup<int>(
        groupValue: _answers[question.id],
        onChanged: (option) => setState(() => _answers[question.id] = option!),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('$number. ${question.text}'),
            for (final (index, option) in question.options.indexed)
              RadioListTile<int>(
                key: Key('quiz-option-${question.id}-${index + 1}'),
                contentPadding: EdgeInsets.zero,
                value: index + 1,
                title: Text(option),
              ),
          ],
        ),
      ),
    ),
  );

  List<Widget> _form(QuizEpisodeView view) => [
    Text(
      _left > Duration.zero && !_closed
          ? 'Time left: ${_duration(_left)}'
          : 'This quiz has closed.',
      key: const Key('quiz-time-left'),
    ),
    for (final (index, question) in view.questions.indexed)
      _question(index + 1, question),
    if (_message case final message?)
      Padding(
        padding: const EdgeInsets.symmetric(vertical: 8),
        child: Text(message, key: const Key('quiz-message')),
      ),
    const SizedBox(height: 8),
    FilledButton(
      key: const Key('quiz-send'),
      onPressed: _sending ? null : () => _send(view),
      child: Text(_failed ? 'Send again' : 'Send'),
    ),
  ];

  List<Widget> _result(QuizEpisodeView view, QuizResult result) => [
    const Text('Your entry was received.', key: Key('quiz-received')),
    Text(
      'You scored ${result.correct} out of ${result.questions}.',
      key: const Key('quiz-score'),
    ),
    if (view.reason case final reason?) Text(reason),
    for (final (index, answer) in result.answers.indexed)
      Card(
        child: ListTile(
          title: Text('${index + 1}. ${answer.text}'),
          subtitle: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Your answer: ${answer.yourOption == null ? 'none' : answer.options[answer.yourOption! - 1]}',
              ),
              Text(
                'Correct answer: ${answer.options[answer.correctOption - 1]}',
              ),
            ],
          ),
          trailing: Icon(
            answer.yourOption == answer.correctOption
                ? Icons.check_circle
                : Icons.cancel,
          ),
        ),
      ),
  ];

  Widget _body(QuizEpisodeView view) => SingleChildScrollView(
    padding: const EdgeInsets.all(16),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (view.bannerUrl case final banner?)
          Padding(
            key: const Key('quiz-banner-picture'),
            padding: const EdgeInsets.only(bottom: 8),
            child: QuizBannerPicture(path: banner),
          ),
        Text(view.title, style: Theme.of(context).textTheme.headlineSmall),
        if (view.kind == 'mega')
          Text(
            'Episode ${widget.episode}',
            style: Theme.of(context).textTheme.titleMedium,
          ),
        const SizedBox(height: 8),
        if (view.result case final result?)
          ..._result(view, result)
        else if (_started && view.state == 'open')
          ..._form(view)
        else
          ..._intro(view),
        if (view.winnersPublished && (view.state != 'open' || !_started))
          QuizWinnersLink(id: widget.id),
        if (view.kind == 'mega' && (view.state != 'open' || !_started))
          TextButton(
            key: const Key('quiz-episodes'),
            onPressed: () => context.canPop()
                ? context.pop()
                : context.go('/quiz/${widget.id}'),
            child: const Text('Back to the episodes'),
          ),
      ],
    ),
  );

  @override
  Widget build(BuildContext context) {
    final view = _view;
    final Widget body;
    if (_loadError case final error?) {
      body = AppErrorView(error: error, onRetry: _load);
    } else if (view == null) {
      body = const Center(child: CircularProgressIndicator());
    } else {
      body = _body(view);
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
