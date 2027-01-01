import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';
import '../widgets/mcq_words.dart';

/// The boxes of one question, in the order of [McqQuestion]'s fields.
class _Question {
  _Question(McqQuestion from)
    : boxes = [
        for (final text in from.toJson().values)
          TextEditingController(text: text),
      ];

  static const names = [
    'question',
    'answer',
    'option1',
    'option2',
    'option3',
    'reason1',
    'reason2',
    'reason3',
  ];

  static const labels = [
    'Question',
    'Right answer',
    'Other answer 1',
    'Other answer 2',
    'Other answer 3',
    'Why not 1',
    'Why not 2',
    'Why not 3',
  ];

  final List<TextEditingController> boxes;

  McqQuestion get value => McqQuestion(
    question: boxes[0].text,
    answer: boxes[1].text,
    option1: boxes[2].text,
    option2: boxes[3].text,
    option3: boxes[4].text,
    reason1: boxes[5].text,
    reason2: boxes[6].text,
    reason3: boxes[7].text,
  );

  void dispose() {
    for (final box in boxes) {
      box.dispose();
    }
  }
}

/// Writes or changes one lesson in one language and saves it as a draft.
/// Without [setId] it is a new lesson, which starts in English with its code
/// and levels. A translation shows the English above each question.
class McqEditorScreen extends ConsumerStatefulWidget {
  const McqEditorScreen({
    super.key,
    required this.language,
    this.setId,
    this.text,
    this.english,
  });

  final McqLanguage language;
  final int? setId;
  final McqText? text;
  final McqText? english;

  @override
  ConsumerState<McqEditorScreen> createState() => _McqEditorScreenState();
}

class _McqEditorScreenState extends ConsumerState<McqEditorScreen> {
  /// The class level ids a new lesson can be offered to.
  static const _levelNames = {2: 'Abuzar', 3: 'Miqdad', 4: 'Ammar'};

  late final _code = TextEditingController();
  late final _topic = TextEditingController(text: widget.text?.topic);
  late final _subject = TextEditingController(text: widget.text?.subject);
  late final _lesson = TextEditingController(text: widget.text?.lesson);
  late final _name = TextEditingController(text: widget.text?.name);
  late final List<_Question> _questions = [
    for (final q in _start()) _Question(q),
  ];
  final Set<int> _levels = {};
  bool _changed = false;
  bool _saving = false;

  /// A new translation starts with an empty question for each English one.
  List<McqQuestion> _start() =>
      widget.text?.questions ??
      List.filled(widget.english?.questions.length ?? 0, const McqQuestion());

  @override
  void dispose() {
    for (final box in [_code, _topic, _subject, _lesson, _name]) {
      box.dispose();
    }
    for (final question in _questions) {
      question.dispose();
    }
    super.dispose();
  }

  void _touch() {
    if (!_changed) setState(() => _changed = true);
  }

  Future<void> _save() async {
    setState(() => _saving = true);
    final content = McqContent(
      topic: _topic.text,
      subject: _subject.text,
      lesson: _lesson.text,
      name: _name.text,
      questions: [for (final q in _questions) q.value],
    );
    final repository = ref.read(standardMcqsRepositoryProvider);
    try {
      if (widget.setId case final id?) {
        await repository.save(
          id,
          widget.language,
          widget.text?.version ?? 0,
          content,
        );
      } else {
        await repository.create(_code.text, _levels.toList()..sort(), content);
      }
    } catch (e) {
      if (!mounted) return;
      setState(() => _saving = false);
      AppSnackBar.showError(context, message: userMessage(e));
      return;
    }
    if (!mounted) return;
    setState(() => _changed = false);
    AppSnackBar.showSuccess(context, message: 'Saved as a draft.');
    Navigator.of(context).pop(true);
  }

  Future<void> _leave() async {
    final leave = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Leave without saving?'),
        content: const Text('What you typed here will be lost.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Keep editing'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Leave'),
          ),
        ],
      ),
    );
    if (leave != true || !mounted) return;
    setState(() => _changed = false);
    Navigator.of(context).pop();
  }

  /// A box whose reading direction follows what is typed in it.
  Widget _box(String key, String label, TextEditingController controller) =>
      Padding(
        padding: const EdgeInsets.only(top: 8),
        child: ValueListenableBuilder(
          valueListenable: controller,
          builder: (_, value, _) => TextField(
            key: Key(key),
            controller: controller,
            textDirection: directionOf(value.text),
            minLines: 1,
            maxLines: null,
            onChanged: (_) => _touch(),
            decoration: InputDecoration(labelText: label),
          ),
        ),
      );

  Widget _headings() {
    final english = widget.english;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (widget.setId == null) ...[
          _box('mcq-code', 'Code, for example MK-AQ-AD-01', _code),
          Wrap(
            spacing: 8,
            children: [
              for (final level in _levelNames.entries)
                FilterChip(
                  key: Key('mcq-level-${level.key}'),
                  label: Text(level.value),
                  selected: _levels.contains(level.key),
                  onSelected: (on) => setState(() {
                    on ? _levels.add(level.key) : _levels.remove(level.key);
                    _changed = true;
                  }),
                ),
            ],
          ),
        ],
        if (english != null)
          for (final heading in [
            english.topic,
            english.subject,
            english.lesson,
            english.name,
          ])
            McqWords(heading),
        _box('mcq-topic', 'Topic', _topic),
        _box('mcq-subject', 'Subject', _subject),
        _box('mcq-lesson', 'Lesson number', _lesson),
        _box('mcq-name', 'Name', _name),
      ],
    );
  }

  Widget _question(int index) {
    final english = widget.english?.questions;
    return Padding(
      padding: const EdgeInsets.only(top: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Text(
                'Question ${index + 1}',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              const Spacer(),
              IconButton(
                key: Key('mcq-q$index-remove'),
                tooltip: 'Remove this question',
                icon: const Icon(Icons.delete_outline),
                onPressed: () => setState(() {
                  _questions.removeAt(index).dispose();
                  _changed = true;
                }),
              ),
            ],
          ),
          if (english != null && index < english.length)
            McqQuestionCard(
              number: index + 1,
              question: english[index],
              language: McqLanguage.english,
            ),
          for (var i = 0; i < _Question.names.length; i++)
            KeyedSubtree(
              key: ObjectKey(_questions[index].boxes[i]),
              child: _box(
                'mcq-q$index-${_Question.names[i]}',
                _Question.labels[i],
                _questions[index].boxes[i],
              ),
            ),
        ],
      ),
    );
  }

  Widget _add() => Padding(
    padding: const EdgeInsets.only(top: 16),
    child: OutlinedButton.icon(
      key: const Key('mcq-add-question'),
      onPressed: () => setState(() {
        _questions.add(_Question(const McqQuestion()));
        _changed = true;
      }),
      icon: const Icon(Icons.add),
      label: const Text('Add a question'),
    ),
  );

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_changed,
    onPopInvokedWithResult: (didPop, _) {
      if (!didPop) _leave();
    },
    child: Scaffold(
      appBar: AppBar(
        title: Text(
          widget.setId == null ? 'New lesson' : widget.language.label,
        ),
        actions: [
          TextButton(
            key: const Key('mcq-save'),
            onPressed: _saving ? null : _save,
            child: const Text('Save draft'),
          ),
        ],
      ),
      body: ListView.builder(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        itemCount: _questions.length + 2,
        itemBuilder: (_, i) => switch (i) {
          0 => _headings(),
          _ when i > _questions.length => _add(),
          _ => _question(i - 1),
        },
      ),
    ),
  );
}
