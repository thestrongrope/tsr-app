import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_error_view.dart';
import '../models/competition.dart';
import '../models/question_form.dart';
import '../providers/competition_provider.dart';

/// One episode's questions: 2 to 6 options each, one marked correct. A save
/// replaces them all; once members have entered it asks first.
class CompetitionQuestionsScreen extends ConsumerStatefulWidget {
  const CompetitionQuestionsScreen({
    super.key,
    required this.id,
    required this.episode,
  });

  final int id;
  final int episode;

  @override
  ConsumerState<CompetitionQuestionsScreen> createState() =>
      _CompetitionQuestionsScreenState();
}

class _CompetitionQuestionsScreenState
    extends ConsumerState<CompetitionQuestionsScreen> {
  static const _maxQuestions = 50;

  QuestionListForm? _form;
  Object? _loadError;
  String? _message;
  bool _saving = false;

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
      final read = await ref
          .read(competitionRepositoryProvider)
          .questions(widget.id, widget.episode);
      if (mounted) setState(() => _form = QuestionListForm(read));
    } catch (e) {
      if (mounted) setState(() => _loadError = e);
    }
  }

  void _change(VoidCallback change) => setState(() {
    change();
    _message = null;
  });

  Future<void> _save(QuestionListForm form) async {
    final List<CompetitionQuestion> questions;
    try {
      questions = form.questionsToSave();
    } on FormatException catch (e) {
      setState(() => _message = e.message);
      return;
    }
    final confirmEntries = form.entries > 0;
    if (confirmEntries && !await _agreesToChange(form.entries)) return;
    if (!mounted) return;
    setState(() {
      _saving = true;
      _message = null;
    });
    String message;
    try {
      final saved = await ref
          .read(competitionRepositoryProvider)
          .saveQuestions(
            widget.id,
            widget.episode,
            version: form.version,
            questions: questions,
            confirmEntries: confirmEntries,
          );
      // The new questions now have ids, which the next save sends back.
      for (final (index, question) in saved.questions.indexed) {
        form.questions[index].id = question.id;
      }
      form.version = saved.version;
      form.entries = saved.entries;
      message = 'Saved.';
    } catch (e) {
      message = userMessage(e);
      await _readEntries(form);
    }
    if (!mounted) return;
    setState(() {
      _saving = false;
      _message = message;
    });
  }

  /// Members may have entered since the screen was opened: read how many, so
  /// that the next save asks.
  Future<void> _readEntries(QuestionListForm form) async {
    try {
      final read = await ref
          .read(competitionRepositoryProvider)
          .questions(widget.id, widget.episode);
      form.entries = read.entries;
    } catch (e) {
      debugPrint('Entries not read again: ${userMessage(e)}');
    }
  }

  Future<bool> _agreesToChange(int entries) async =>
      await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          title: const Text('Change these questions?'),
          content: Text(
            '${entries == 1 ? '1 member has' : '$entries members have'} entered. '
            'Scores are worked out again when a correct option changes or a '
            'question is removed.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(context, false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              key: const Key('question-confirm'),
              onPressed: () => Navigator.pop(context, true),
              child: const Text('Save'),
            ),
          ],
        ),
      ) ??
      false;

  Widget _option(QuestionForm question, int q, int o) => Row(
    key: ObjectKey(question.options[o]),
    children: [
      Radio<int>(key: Key('question-$q-correct-$o'), value: o + 1),
      Expanded(
        child: TextField(
          key: Key('question-$q-option-$o'),
          controller: question.options[o],
          inputFormatters: [LengthLimitingTextInputFormatter(300)],
          decoration: InputDecoration(labelText: 'Option ${o + 1}'),
        ),
      ),
      if (question.options.length > QuestionForm.minOptions)
        IconButton(
          key: Key('question-$q-remove-option-$o'),
          tooltip: 'Remove option',
          icon: const Icon(Icons.close),
          onPressed: () => _change(() => question.removeOption(o)),
        ),
    ],
  );

  Widget _question(QuestionListForm form, int q) {
    final question = form.questions[q];
    return Card(
      key: ObjectKey(question),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: RadioGroup<int>(
          groupValue: question.correct,
          onChanged: (value) => _change(() => question.correct = value),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              TextField(
                key: Key('question-$q-text'),
                controller: question.text,
                maxLines: null,
                inputFormatters: [LengthLimitingTextInputFormatter(1000)],
                decoration: InputDecoration(labelText: 'Question ${q + 1}'),
              ),
              for (var o = 0; o < question.options.length; o++)
                _option(question, q, o),
              Wrap(
                spacing: 8,
                children: [
                  if (question.options.length < QuestionForm.maxOptions)
                    TextButton(
                      key: Key('question-$q-add-option'),
                      onPressed: () => _change(question.addOption),
                      child: const Text('Add option'),
                    ),
                  TextButton(
                    key: Key('question-$q-remove'),
                    onPressed: () => _change(() => form.remove(q)),
                    child: const Text('Remove question'),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }

  Widget _body(QuestionListForm form) => SingleChildScrollView(
    padding: const EdgeInsets.all(16),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const Text('Mark the correct option of each question.'),
        for (var q = 0; q < form.questions.length; q++) _question(form, q),
        const SizedBox(height: 12),
        if (form.questions.length < _maxQuestions)
          OutlinedButton(
            key: const Key('question-add'),
            onPressed: () => _change(form.add),
            child: const Text('Add question'),
          ),
        if (_message case final message?)
          Padding(
            key: const Key('question-message'),
            padding: const EdgeInsets.only(top: 8),
            child: Text(message),
          ),
        const SizedBox(height: 8),
        FilledButton(
          key: const Key('question-save'),
          onPressed: _saving ? null : () => _save(form),
          child: const Text('Save questions'),
        ),
      ],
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
      appBar: AppBar(title: Text('Questions, episode ${widget.episode}')),
      body: ReadingWidth(child: body),
    );
  }
}
