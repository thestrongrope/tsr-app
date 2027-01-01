import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/reading_width.dart';
import '../../../core/utils/user_message.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/standard_mcqs.dart';
import '../providers/standard_mcqs_provider.dart';

/// Rows copied from a spreadsheet: shown first, then saved as drafts.
class McqPasteScreen extends ConsumerStatefulWidget {
  const McqPasteScreen({super.key});

  @override
  ConsumerState<McqPasteScreen> createState() => _McqPasteScreenState();
}

class _McqPasteScreenState extends ConsumerState<McqPasteScreen> {
  final _text = TextEditingController();
  McqLanguage _language = McqLanguage.english;
  int? _level;

  /// What the server said about the rows as they are now; null once they change.
  McqPaste? _preview;
  bool _busy = false;

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  bool get _ready => !_busy && _level != null && _text.text.trim().isNotEmpty;

  bool get _savable {
    final preview = _preview;
    return _ready &&
        preview != null &&
        preview.faults.isEmpty &&
        preview.lessons.any((l) => l.change != 'same');
  }

  Future<void> _send({required bool preview}) async {
    setState(() => _busy = true);
    try {
      final answer = await ref
          .read(standardMcqsRepositoryProvider)
          .pasteRows(
            _language,
            _level!,
            _text.text,
            preview: preview,
            versions: {
              for (final lesson in _preview?.lessons ?? const <McqPasted>[])
                lesson.code: lesson.version,
            },
          );
      if (!mounted) return;
      if (answer.saved) {
        AppSnackBar.showSuccess(context, message: 'Saved as drafts.');
        Navigator.of(context).pop(true);
        return;
      }
      setState(() => _preview = answer);
    } catch (e) {
      if (!mounted) return;
      AppSnackBar.showError(context, message: userMessage(e));
      // What the preview showed may no longer be so: ask for a new one.
      setState(() => _preview = null);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  static String _change(String change) => switch (change) {
    'new' => 'New',
    'changed' => 'Changed',
    _ => 'No change',
  };

  static String _count(int questions) =>
      '$questions ${questions == 1 ? 'question' : 'questions'}';

  static String _about(McqPasted lesson) {
    final now = lesson.questionsNow;
    return [
      now == null || now == lesson.questions
          ? _count(lesson.questions)
          : '${_count(now)} now, ${lesson.questions} after',
      if (lesson.addsLevel case final level?) 'Will also be offered to $level',
    ].join('\n');
  }

  List<Widget> _result(McqPaste preview) => [
    if (preview.faults.isNotEmpty) ...[
      const Text('Put these rows right before saving:'),
      for (final fault in preview.faults)
        Text(
          'Row ${fault.row}: ${fault.fault}',
          style: TextStyle(color: Theme.of(context).colorScheme.error),
        ),
    ],
    for (final lesson in preview.lessons)
      ListTile(
        title: Text('${lesson.code} · ${lesson.name}'),
        subtitle: Text(_about(lesson)),
        trailing: Text(_change(lesson.change)),
      ),
  ];

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Paste rows')),
    body: ReadingWidth(
      child: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          const Text(
            'Copy the rows from the spreadsheet, without the header row: code, '
            'topic, subject, lesson, name, question, right answer, three other '
            'answers and their three reasons.',
          ),
          const SizedBox(height: 16),
          DropdownButtonFormField<McqLanguage>(
            key: const Key('mcq-paste-language'),
            initialValue: _language,
            decoration: const InputDecoration(labelText: 'Language'),
            items: [
              for (final language in McqLanguage.values)
                DropdownMenuItem(value: language, child: Text(language.label)),
            ],
            onChanged: (language) => setState(() {
              _language = language!;
              _preview = null;
            }),
          ),
          const SizedBox(height: 16),
          DropdownButtonFormField<int>(
            key: const Key('mcq-paste-level'),
            initialValue: _level,
            decoration: const InputDecoration(labelText: 'Level'),
            items: const [
              DropdownMenuItem(value: 2, child: Text('Abuzar')),
              DropdownMenuItem(value: 3, child: Text('Miqdad')),
              DropdownMenuItem(value: 4, child: Text('Ammar')),
            ],
            onChanged: (level) => setState(() {
              _level = level;
              _preview = null;
            }),
          ),
          const SizedBox(height: 16),
          TextField(
            key: const Key('mcq-paste-text'),
            controller: _text,
            minLines: 6,
            maxLines: 12,
            decoration: const InputDecoration(
              labelText: 'Rows',
              border: OutlineInputBorder(),
            ),
            onChanged: (_) => setState(() => _preview = null),
          ),
          const SizedBox(height: 8),
          OutlinedButton(
            key: const Key('mcq-paste-preview'),
            onPressed: _ready ? () => _send(preview: true) : null,
            child: const Text('Preview'),
          ),
          const SizedBox(height: 8),
          FilledButton(
            key: const Key('mcq-paste-save'),
            onPressed: _savable ? () => _send(preview: false) : null,
            child: const Text('Save as drafts'),
          ),
          if (_preview case final preview?) ..._result(preview),
        ],
      ),
    ),
  );
}
