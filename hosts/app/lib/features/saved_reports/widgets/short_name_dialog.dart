import 'package:flutter/material.dart';

import 'saved_failure.dart';

/// The days a saved report may cover.
const _periods = [7, 28, 90, 365];
const _usualPeriod = 28;

/// Asks for the short name of a query, and with [askDays] how many days it
/// covers. [submit] gets a null name to clear [current]. It closes once that
/// worked, answering true, and shows why when it did not.
class ShortNameDialog extends StatefulWidget {
  const ShortNameDialog({
    super.key,
    required this.title,
    required this.submit,
    this.current,
    this.askDays = false,
  });

  final String title;
  final String? current;
  final bool askDays;
  final Future<void> Function(String? shortName, int? days) submit;

  @override
  State<ShortNameDialog> createState() => _ShortNameDialogState();
}

class _ShortNameDialogState extends State<ShortNameDialog> {
  late final _name = TextEditingController(text: widget.current);
  int _days = _usualPeriod;
  bool _busy = false;
  String? _failure;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  Future<void> _send(String? shortName) async {
    setState(() {
      _busy = true;
      _failure = null;
    });
    try {
      await widget.submit(shortName, widget.askDays ? _days : null);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _busy = false;
        _failure = savedFailureText(e, 'That did not work. Please try again.');
      });
      return;
    }
    if (mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) {
    final name = _name.text.trim();
    final failure = _failure;
    return AlertDialog(
      title: Text(widget.title),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            TextField(
              controller: _name,
              autofocus: true,
              maxLength: 40,
              decoration: const InputDecoration(
                labelText: 'Short name',
                helperText: 'Letters, digits and dashes, at least 2.',
                helperMaxLines: 2,
              ),
              onChanged: (_) => setState(() {}),
            ),
            if (widget.askDays) ...[
              const SizedBox(height: 12),
              DropdownButtonFormField<int>(
                initialValue: _days,
                isExpanded: true,
                decoration: const InputDecoration(
                  labelText: 'Period',
                  helperText:
                      'It was asked for fixed dates. Saved, it covers the days '
                      'up to yesterday.',
                  helperMaxLines: 3,
                ),
                items: [
                  for (final days in _periods)
                    DropdownMenuItem(
                      value: days,
                      child: Text('The last $days days'),
                    ),
                ],
                onChanged: (days) => _days = days ?? _usualPeriod,
              ),
            ],
            if (failure != null)
              Padding(
                padding: const EdgeInsets.only(top: 12),
                child: Semantics(
                  liveRegion: true,
                  child: Text(
                    failure,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
      actions: [
        if (widget.current != null)
          TextButton(
            onPressed: _busy ? null : () => _send(null),
            child: const Text('Remove short name'),
          ),
        TextButton(
          onPressed: _busy ? null : () => Navigator.of(context).pop(false),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: _busy || name.isEmpty ? null : () => _send(name),
          child: const Text('Save'),
        ),
      ],
    );
  }
}
