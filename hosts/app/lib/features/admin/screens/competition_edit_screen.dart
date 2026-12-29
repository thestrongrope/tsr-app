import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition.dart';
import '../models/competition_form.dart';
import '../providers/competition_provider.dart';
import 'competition_questions_screen.dart';
import 'competition_run_screen.dart';

/// Prepares one quiz of our own: name, winners frame, dates, prizes, passing score and
/// excluded countries; for a Mega quiz also its episodes, the minimum and the
/// winner announcement. Shows what is still missing. The server checks every
/// value and names what it refuses.
class CompetitionEditScreen extends ConsumerStatefulWidget {
  const CompetitionEditScreen({super.key, required this.id});

  final int id;

  @override
  ConsumerState<CompetitionEditScreen> createState() =>
      _CompetitionEditScreenState();
}

class _CompetitionEditScreenState extends ConsumerState<CompetitionEditScreen> {
  CompetitionForm? _form;
  Object? _loadError;
  String? _message;
  bool _saving = false;

  /// True while the screen holds something not yet saved.
  bool _dirty = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _form?.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    setState(() => _loadError = null);
    try {
      final quiz = await ref.read(competitionRepositoryProvider).get(widget.id);
      if (mounted) _show(quiz);
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  void _show(Competition quiz) {
    final old = _form;
    setState(() {
      _form = CompetitionForm(quiz);
      _dirty = false;
    });
    // After the frame: the old fields still hold the old controllers.
    WidgetsBinding.instance.addPostFrameCallback((_) => old?.dispose());
  }

  void _change([VoidCallback? change]) => setState(() {
    change?.call();
    _dirty = true;
    _message = null;
  });

  Future<void> _save() async {
    final form = _form!;
    final Map<String, dynamic> body;
    try {
      body = form.body();
    } on FormatException catch (e) {
      setState(() => _message = e.message);
      return;
    }
    setState(() {
      _saving = true;
      _message = null;
    });
    try {
      final saved = await ref
          .read(competitionRepositoryProvider)
          .save(widget.id, body);
      if (!mounted) return;
      _show(saved);
      _message = 'Saved.';
    } catch (e) {
      if (!mounted) return;
      _message = userMessage(e);
    }
    setState(() => _saving = false);
  }

  Future<void> _removeEpisode(CompetitionForm form, int index) async {
    final episode = form.episodes[index];
    if (episode.questionCount > 0) {
      final sure = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          title: const Text('Remove this episode?'),
          content: Text(
            episode.questionCount == 1
                ? 'Episode ${index + 1} has 1 question. '
                      'It is removed with it when you save.'
                : 'Episode ${index + 1} has ${episode.questionCount} questions. '
                      'They are removed with it when you save.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              key: const Key('competition-confirm'),
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Remove'),
            ),
          ],
        ),
      );
      if (sure != true || !mounted) return;
    }
    _change(() => form.removeEpisode(index));
  }

  Future<void> _openQuestions(int number) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) =>
            CompetitionQuestionsScreen(id: widget.id, episode: number),
      ),
    );
    if (mounted) await _load();
  }

  Future<void> _openRun(Competition quiz) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(builder: (_) => CompetitionRunScreen(quiz: quiz)),
    );
    if (mounted) await _load();
  }

  Widget _field(
    String key,
    TextEditingController controller,
    String label, {
    String? hint,
    int lines = 1,
  }) => Padding(
    padding: const EdgeInsets.only(bottom: 12),
    child: TextFormField(
      key: Key(key),
      controller: controller,
      minLines: lines,
      maxLines: lines == 1 ? 1 : null,
      decoration: InputDecoration(labelText: label, hintText: hint),
    ),
  );

  Widget _time(String key, TextEditingController controller, String label) =>
      _field(key, controller, label, hint: '2027-01-05 19:00');

  Widget _heading(String text) => Padding(
    padding: const EdgeInsets.only(top: 12, bottom: 8),
    child: Text(text, style: Theme.of(context).textTheme.titleMedium),
  );

  Widget _missing(Competition quiz) => Column(
    key: const Key('competition-missing'),
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      if (quiz.missing.isEmpty)
        Text(
          quiz.state == liveState
              ? 'Nothing is missing. This quiz is live.'
              : 'Nothing is missing. This quiz is in testing.',
        )
      else ...[
        Text(
          quiz.state == liveState
              ? 'Live. Still missing:'
              : 'In testing. Still missing:',
        ),
        for (final line in quiz.missing) Text(line),
      ],
    ],
  );

  List<Widget> _look(CompetitionForm form) => [
    _heading('Name'),
    _field('competition-title', form.title, 'Title'),
    _field('competition-series', form.series, 'Series'),
    _field('competition-frame', form.frame, 'Winners frame picture (https)'),
  ];

  List<Widget> _dates(CompetitionForm form) => [
    _heading('Dates'),
    const Padding(
      padding: EdgeInsets.only(bottom: 8),
      child: Text('All dates and times are in India time.'),
    ),
    _time('competition-registration', form.registration, 'Registration opens'),
    if (!form.quiz.isMega)
      _time('competition-start-0', form.episodes.first.start, 'Quiz starts'),
    _time(
      'competition-ends',
      form.ends,
      form.quiz.isMega ? 'Winner announcement episode starts' : 'Quiz ends',
    ),
    _time('competition-leaves', form.leaves, 'Leaves the Home screen'),
  ];

  Widget _questionsButton(int index, CompetitionEpisodeForm episode) {
    if (episode.id == null) {
      return const Text('Save to add its questions.');
    }
    return OutlinedButton(
      key: Key('competition-questions-$index'),
      onPressed: _dirty ? null : () => _openQuestions(index + 1),
      child: Text('Questions (${episode.questionCount})'),
    );
  }

  List<Widget> _episodes(CompetitionForm form) => [
    _heading(form.quiz.isMega ? 'Episodes' : 'Questions'),
    for (final (index, episode) in form.episodes.indexed)
      Column(
        key: ObjectKey(episode),
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (form.quiz.isMega)
            _time(
              'competition-start-$index',
              episode.start,
              'Episode ${index + 1} starts',
            ),
          Wrap(
            spacing: 8,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              _questionsButton(index, episode),
              if (form.quiz.isMega && form.episodes.length > 1)
                TextButton(
                  key: Key('competition-remove-episode-$index'),
                  onPressed: () => _removeEpisode(form, index),
                  child: const Text('Remove episode'),
                ),
            ],
          ),
          const SizedBox(height: 12),
        ],
      ),
    if (_dirty) const Text('Save your changes before you open the questions.'),
    if (form.quiz.isMega) ...[
      OutlinedButton(
        key: const Key('competition-add-episode'),
        onPressed: () => _change(form.addEpisode),
        child: const Text('Add episode'),
      ),
      const SizedBox(height: 12),
      _field(
        'competition-minimum',
        form.minimum,
        'Episodes to pass for the overall prizes (empty: all)',
      ),
    ],
  ];

  List<Widget> _prizes(CompetitionForm form) => [
    _heading('Prizes and scoring'),
    for (final (index, prize) in form.prizes.indexed)
      Row(
        key: ObjectKey(prize),
        children: [
          Expanded(
            flex: 2,
            child: _field(
              'competition-prize-label-$index',
              prize.label,
              'Prize',
            ),
          ),
          const SizedBox(width: 8),
          Expanded(
            child: _field(
              'competition-prize-winners-$index',
              prize.winners,
              'Winners',
            ),
          ),
          IconButton(
            key: Key('competition-remove-prize-$index'),
            tooltip: 'Remove prize',
            icon: const Icon(Icons.delete_outline),
            onPressed: () => _change(() => form.removePrize(index)),
          ),
        ],
      ),
    OutlinedButton(
      key: const Key('competition-add-prize'),
      onPressed: () => _change(form.addPrize),
      child: const Text('Add prize'),
    ),
    const SizedBox(height: 12),
    _field('competition-passing', form.passing, 'Passing score (percent)'),
    _field(
      'competition-countries',
      form.countries,
      'Excluded countries, one on each line',
      lines: 3,
    ),
    _field(
      'competition-recent',
      form.recent,
      'Past episodes whose winners are left out',
    ),
    _field(
      'competition-rules-text',
      form.rules,
      'Text added to the rules',
      lines: 3,
    ),
  ];

  Widget _body(CompetitionForm form) => SingleChildScrollView(
    padding: const EdgeInsets.all(16),
    child: Form(
      onChanged: _change,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          _missing(form.quiz),
          ..._look(form),
          ..._dates(form),
          ..._episodes(form),
          ..._prizes(form),
          if (_message case final message?)
            Padding(
              key: const Key('competition-message'),
              padding: const EdgeInsets.only(bottom: 8),
              child: Text(message),
            ),
          FilledButton(
            key: const Key('competition-save'),
            onPressed: _saving ? null : _save,
            child: const Text('Save'),
          ),
          if (!form.quiz.isMega) ...[
            const SizedBox(height: 8),
            OutlinedButton(
              key: const Key('competition-run'),
              onPressed: _dirty ? null : () => _openRun(form.quiz),
              child: const Text('Run this quiz'),
            ),
          ],
        ],
      ),
    ),
  );

  @override
  Widget build(BuildContext context) {
    final form = _form;
    final Widget body;
    if (_loadError case final error?) {
      body = AppErrorView(error: error, onRetry: _load);
    } else if (form == null) {
      body = const Center(child: CircularProgressIndicator());
    } else {
      body = _body(form);
    }
    return Scaffold(
      appBar: AppBar(
        title: Text(
          form == null ? 'Quiz' : '${competitionKindName(form.quiz.kind)} quiz',
        ),
      ),
      body: ReadingWidth(child: body),
    );
  }
}
