import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/utils/user_message.dart';
import '../providers/meetings_provider.dart';

const _maxReason = 500;

/// `one` or `following`; null when the member goes back.
Future<String?> chooseScope(BuildContext context) => showDialog<String>(
  context: context,
  builder: (context) => SimpleDialog(
    title: const Text('Which meetings?'),
    children: [
      for (final (scope, label) in const [
        ('one', 'This one'),
        ('following', 'This and all after it'),
      ])
        SimpleDialogOption(
          padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 14),
          onPressed: () => Navigator.pop(context, scope),
          child: Text(label),
        ),
    ],
  ),
);

/// Why the meeting is cancelled; null when the member goes back.
class CancelReasonDialog extends StatefulWidget {
  const CancelReasonDialog({super.key});

  @override
  State<CancelReasonDialog> createState() => _CancelReasonDialogState();
}

class _CancelReasonDialogState extends State<CancelReasonDialog> {
  final _reason = TextEditingController();

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final reason = _reason.text.trim();
    return AlertDialog(
      title: const Text('Why is it cancelled?'),
      scrollable: true,
      content: TextField(
        key: const ValueKey('cancel-reason'),
        controller: _reason,
        autofocus: true,
        maxLength: _maxReason,
        maxLines: null,
        decoration: const InputDecoration(labelText: 'Reason'),
        onChanged: (_) => setState(() {}),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Back'),
        ),
        TextButton(
          onPressed: reason.isEmpty
              ? null
              : () => Navigator.pop(context, reason),
          child: const Text('Cancel meeting'),
        ),
      ],
    );
  }
}

/// A person found by their whole member number: the name first, then confirm.
class AddByNumberDialog extends ConsumerStatefulWidget {
  const AddByNumberDialog({super.key, required this.meetingId});

  final int meetingId;

  @override
  ConsumerState<AddByNumberDialog> createState() => _AddByNumberDialogState();
}

class _AddByNumberDialogState extends ConsumerState<AddByNumberDialog> {
  final _number = TextEditingController();
  ({int number, String name})? _found;
  String? _error;
  bool _busy = false;

  @override
  void dispose() {
    _number.dispose();
    super.dispose();
  }

  Future<void> _find() async {
    final number = int.tryParse(_number.text);
    if (number == null || _busy) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final name = await ref
          .read(meetingsRepositoryProvider)
          .lookUp(widget.meetingId, number);
      if (mounted) setState(() => _found = (number: number, name: name));
    } catch (e) {
      if (mounted) setState(() => _error = userMessage(e));
    }
    if (mounted) setState(() => _busy = false);
  }

  @override
  Widget build(BuildContext context) {
    final found = _found;
    return AlertDialog(
      title: const Text('Add a person'),
      scrollable: true,
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          TextField(
            key: const ValueKey('add-number'),
            controller: _number,
            autofocus: true,
            keyboardType: TextInputType.number,
            inputFormatters: [
              FilteringTextInputFormatter.digitsOnly,
              LengthLimitingTextInputFormatter(9),
            ],
            decoration: const InputDecoration(labelText: 'Member number'),
            // A changed number is another person.
            onChanged: (_) => setState(() => _found = null),
            onSubmitted: (_) => _find(),
          ),
          if (found != null)
            Text(found.name, style: Theme.of(context).textTheme.titleMedium),
          if (_error case final error?)
            Text(
              error,
              style: TextStyle(color: Theme.of(context).colorScheme.error),
            ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Back'),
        ),
        if (found == null)
          TextButton(
            key: const ValueKey('add-find'),
            onPressed: _busy ? null : _find,
            child: const Text('Find'),
          )
        else
          TextButton(
            key: const ValueKey('add-confirm'),
            onPressed: () => Navigator.pop(context, found),
            child: const Text('Add'),
          ),
      ],
    );
  }
}

Future<({int number, String name})?> addByNumber(
  BuildContext context,
  int meetingId,
) => showDialog<({int number, String name})>(
  context: context,
  builder: (_) => AddByNumberDialog(meetingId: meetingId),
);
