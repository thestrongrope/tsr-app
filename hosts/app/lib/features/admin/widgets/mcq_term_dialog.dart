import 'package:flutter/material.dart';

import '../models/standard_mcqs.dart';
import 'mcq_words.dart';

/// One agreed name: its text, and for a new one its kind and English name too.
class McqTermDialog extends StatefulWidget {
  const McqTermDialog({super.key, this.term});

  static const kinds = {'topic': 'Topic', 'subject': 'Subject', 'word': 'Word'};

  /// The name to change; none to add one.
  final McqTerm? term;

  @override
  State<McqTermDialog> createState() => _McqTermDialogState();
}

class _McqTermDialogState extends State<McqTermDialog> {
  late String _kind = widget.term?.kind ?? 'subject';
  late final _english = TextEditingController(text: widget.term?.english);
  late final _text = TextEditingController(text: widget.term?.text);

  @override
  void dispose() {
    _english.dispose();
    _text.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final term = widget.term;
    return AlertDialog(
      title: Text(term == null ? 'Add a name' : term.english),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        spacing: 8,
        children: [
          if (term == null) ...[
            DropdownButtonFormField<String>(
              key: const Key('mcq-term-kind'),
              initialValue: _kind,
              items: [
                for (final kind in McqTermDialog.kinds.entries)
                  DropdownMenuItem(value: kind.key, child: Text(kind.value)),
              ],
              onChanged: (kind) => setState(() => _kind = kind ?? _kind),
            ),
            TextField(
              key: const Key('mcq-term-english'),
              controller: _english,
              decoration: const InputDecoration(labelText: 'English'),
            ),
          ],
          ValueListenableBuilder(
            valueListenable: _text,
            builder: (_, value, _) => TextField(
              key: const Key('mcq-term-text'),
              controller: _text,
              textDirection: directionOf(value.text),
              decoration: InputDecoration(
                labelText: 'In this language',
                helperText: _kind == 'word' ? 'Empty removes the word' : null,
              ),
            ),
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('mcq-term-save'),
          onPressed: () => Navigator.pop(
            context,
            McqTerm(_kind, _english.text.trim(), _text.text.trim()),
          ),
          child: const Text('Save'),
        ),
      ],
    );
  }
}
