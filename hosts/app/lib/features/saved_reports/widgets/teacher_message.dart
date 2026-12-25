import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_client.dart';
import '../../../core/utils/api_datetime.dart';
import '../../reports/models/this_week.dart';
import '../../reports/providers/reports_provider.dart';
import '../models/saved_report.dart';
import '../providers/saved_reports_provider.dart';

// The WhatsApp button of a saved report's row (458). The reader sends the
// message from their own WhatsApp, so the app only ever says it was opened.
// The teacher's number goes into the link and nowhere else: not on screen, not
// in a log, and no longer than the dialog.

/// What a row offers: the button where the number may be seen, and who last
/// opened the message.
class TeacherMessageAction extends StatelessWidget {
  const TeacherMessageAction({
    super.key,
    required this.message,
    required this.rowName,
    required this.onPressed,
    this.oneLine = false,
  });

  /// In a table row, which has no room for a second line.
  final bool oneLine;

  final SavedRowMessage message;

  /// The row's first cell, to tell one button from another.
  final String rowName;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    final opened = _openedText();
    final parts = [
      if (message.canOpen)
        Tooltip(
          message: 'Message the teacher of $rowName',
          child: OutlinedButton(
            onPressed: onPressed,
            child: const Text('Message'),
          ),
        ),
      if (opened != null)
        Text(opened, style: Theme.of(context).textTheme.bodySmall),
    ];
    if (oneLine) {
      return Row(mainAxisSize: MainAxisSize.min, spacing: 8, children: parts);
    }
    return Wrap(
      spacing: 8,
      crossAxisAlignment: WrapCrossAlignment.center,
      children: parts,
    );
  }

  String? _openedText() {
    final at = parseApiLocalDateTime(message.openedAt);
    if (at == null) return null;
    final by = message.openedBy;
    final who = by == null ? '' : ' by $by';
    return 'Opened$who on ${formatSavedDay(isoDay(at))}';
  }
}

/// Shows the message and opens WhatsApp once the reader confirms it.
class TeacherMessageDialog extends ConsumerStatefulWidget {
  const TeacherMessageDialog({
    super.key,
    required this.request,
    required this.onOpened,
  });

  /// With `open: false`; confirming asks again with `open: true`.
  final SavedMessageRequest request;

  /// Called once the server has recorded the opening.
  final VoidCallback onOpened;

  @override
  ConsumerState<TeacherMessageDialog> createState() =>
      _TeacherMessageDialogState();
}

class _TeacherMessageDialogState extends ConsumerState<TeacherMessageDialog> {
  /// The text shown, which is the text sent.
  String? _text;
  String? _failure;

  /// The chat to open by hand, when the window may not have opened.
  Uri? _link;
  bool _opening = false;

  @override
  void initState() {
    super.initState();
    _loadText();
  }

  Future<void> _loadText() async {
    try {
      final message = await ref.read(sendSavedMessageProvider)(widget.request);
      if (mounted) setState(() => _text = message.text);
    } catch (e) {
      if (mounted) {
        setState(() {
          _failure = _words(e, 'The message could not be loaded.');
        });
      }
    }
  }

  Future<void> _open(String text) async {
    // Checked here: a second tap can arrive before the button is redrawn.
    if (_opening) return;
    setState(() {
      _opening = true;
      _failure = null;
    });
    final Uri link;
    try {
      link = await _record(text);
    } catch (e) {
      // Every failure, or the dialog would stay locked.
      _fail(_words(e, 'The message could not be opened.'));
      return;
    }
    widget.onOpened();
    final launched = await _launch(link);
    if (!mounted) return;
    if (launched && !ref.read(savedMessageInBrowserProvider)) {
      Navigator.of(context).pop();
      return;
    }
    setState(() {
      _opening = false;
      _link = link;
    });
  }

  /// Records the opening and builds the chat's link with [text].
  Future<Uri> _record(String text) async {
    final request = widget.request;
    final message = await ref.read(sendSavedMessageProvider)((
      reportKey: request.reportKey,
      id: request.id,
      gender: request.gender,
      from: request.from,
      to: request.to,
      open: true,
    ));
    final digits = dialableNumber(message.number ?? '');
    if (digits.isEmpty) throw const FormatException('no number');
    return Uri.https('wa.me', '/$digits', {'text': text});
  }

  Future<bool> _launch(Uri link) async {
    try {
      return await ref.read(thisWeekLaunchProvider)(link);
    } catch (_) {
      // Not logged: the error can print the link, which holds the number. The
      // dialog then offers the link.
      return false;
    }
  }

  /// The server's words where it sent some.
  String _words(Object error, String fallback) =>
      error is ApiException && error.message.trim().isNotEmpty
      ? error.message
      : fallback;

  void _fail(String words) {
    if (!mounted) return;
    setState(() {
      _opening = false;
      _failure = words;
    });
  }

  @override
  Widget build(BuildContext context) {
    final text = _text;
    final failure = _failure;
    final link = _link;

    return PopScope(
      canPop: !_opening,
      child: AlertDialog(
        title: const Text('Message the teacher'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (text != null) Text(text),
              if (text == null && failure == null)
                const Center(child: CircularProgressIndicator()),
              if (failure != null)
                Text(
                  failure,
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              if (link != null) ...[
                const SizedBox(height: 12),
                const Text('If WhatsApp did not open, use this link.'),
              ],
            ],
          ),
        ),
        actions: [
          TextButton(
            onPressed: _opening ? null : () => Navigator.of(context).pop(),
            child: Text(link == null ? 'Cancel' : 'Close'),
          ),
          if (link != null)
            // Straight from the tap, so a browser lets the window open.
            FilledButton(
              onPressed: () => _launch(link),
              child: const Text('Open the chat'),
            )
          else if (text != null)
            FilledButton(
              onPressed: _opening ? null : () => _open(text),
              child: const Text('Open WhatsApp'),
            ),
        ],
      ),
    );
  }
}
