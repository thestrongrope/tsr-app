import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../models/feedback_item.dart';
import '../repositories/feedback_repository.dart';

/// The reviewer's answer. [note] is null when it is blank or not wanted,
/// [releasedVersion] when it is blank.
typedef HandleChoice = ({
  bool tellSender,
  String? note,
  String? releasedVersion,
});

/// Asks whether to tell the sender that their feedback is handled (#437).
/// Null when cancelled.
Future<HandleChoice?> showHandleFeedbackDialog(
  BuildContext context,
  FeedbackItem item,
) => showDialog<HandleChoice>(
  context: context,
  builder: (_) => _HandleFeedbackDialog(item: item),
);

class _HandleFeedbackDialog extends StatefulWidget {
  const _HandleFeedbackDialog({required this.item});

  final FeedbackItem item;

  @override
  State<_HandleFeedbackDialog> createState() => _HandleFeedbackDialogState();
}

class _HandleFeedbackDialogState extends State<_HandleFeedbackDialog> {
  final _note = TextEditingController();
  final _version = TextEditingController();
  bool _tellSender = true;

  String get _releasedVersion => _version.text.trim();

  bool get _versionIsValid =>
      _releasedVersion.isEmpty ||
      FeedbackRepository.releasedVersionPattern.hasMatch(_releasedVersion);

  /// Why there is nothing to choose, or null when there is.
  String? get _cannotTell {
    final toldAt = widget.item.toldAt;
    if (toldAt != null && widget.item.senderHasAccount) {
      return 'The sender was already told on '
          '${DateFormat.yMMMd().format(toldAt.toLocal())}.';
    }
    if (!widget.item.senderHasAccount) {
      return 'This person has no account any more, so nothing will be sent.';
    }
    return null;
  }

  /// What a sender told before will see in My feedback; null otherwise.
  String? get _toldWillSee {
    if (widget.item.toldAt == null || !widget.item.senderHasAccount) {
      return null;
    }
    if (widget.item.toldNote != null) return _earlierNote;
    return _releasedVersion.isEmpty ? _onlyClosed : null;
  }

  // What the member will see in My feedback (#459).
  static const _onlyClosed =
      'In My feedback the member will see only “Closed”.';
  static const _earlierNote =
      'In My feedback the member will see the note they were sent then.';

  @override
  void dispose() {
    _note.dispose();
    _version.dispose();
    super.dispose();
  }

  void _confirm() {
    final note = _note.text.trim();
    Navigator.pop<HandleChoice>(context, (
      tellSender: _tellSender,
      note: _tellSender && note.isNotEmpty ? note : null,
      releasedVersion: _releasedVersion.isEmpty ? null : _releasedVersion,
    ));
  }

  @override
  Widget build(BuildContext context) {
    final cannotTell = _cannotTell;
    return AlertDialog(
      title: const Text('Mark handled'),
      scrollable: true,
      content: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (cannotTell != null)
            _cannotTellText(cannotTell)
          else
            ..._telling(),
          const SizedBox(height: AppTheme.spacingSM),
          _versionField(),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Cancel'),
        ),
        ListenableBuilder(
          listenable: Listenable.merge([_note, _version]),
          builder: (_, _) => FilledButton(
            onPressed:
                (_tellSender && _noteLength > _maxLength) || !_versionIsValid
                ? null
                : _confirm,
            child: const Text('Mark handled'),
          ),
        ),
      ],
    );
  }

  Widget _cannotTellText(String cannotTell) => ValueListenableBuilder(
    valueListenable: _version,
    builder: (_, _, _) => Text([cannotTell, ?_toldWillSee].join(' ')),
  );

  List<Widget> _telling() => [
    SwitchListTile(
      contentPadding: EdgeInsets.zero,
      title: const Text('Tell the sender'),
      value: _tellSender,
      onChanged: (value) => setState(() => _tellSender = value),
    ),
    if (_tellSender) ...[
      const SizedBox(height: AppTheme.spacingSM),
      _noteField(),
    ],
    ListenableBuilder(
      listenable: Listenable.merge([_note, _version]),
      builder: (_, _) =>
          _releasedVersion.isNotEmpty || (_tellSender && _noteLength > 0)
          ? const SizedBox.shrink()
          : const Padding(
              padding: EdgeInsets.only(top: AppTheme.spacingSM),
              child: Text(_onlyClosed),
            ),
    ),
  ];

  Widget _versionField() => ValueListenableBuilder(
    valueListenable: _version,
    builder: (_, _, _) => TextField(
      key: const ValueKey('handle-version'),
      controller: _version,
      decoration: InputDecoration(
        labelText: 'Released in version (optional)',
        hintText: '2.0.4',
        border: const OutlineInputBorder(),
        errorText: _versionIsValid ? null : 'Use a version like 2.0.4',
      ),
    ),
  );

  static const _maxLength = FeedbackRepository.maxNoteLength;

  // Code points, as the server counts. TextField.maxLength counts what the
  // reader sees as one character, so it would let some notes through that the
  // server refuses.
  int get _noteLength => _note.text.trim().runes.length;

  Widget _noteField() => ValueListenableBuilder(
    valueListenable: _note,
    builder: (_, _, _) => TextField(
      key: const ValueKey('handle-note'),
      controller: _note,
      minLines: 2,
      maxLines: 5,
      textCapitalization: TextCapitalization.sentences,
      decoration: InputDecoration(
        labelText: 'Add a note (optional)',
        border: const OutlineInputBorder(),
        counterText: '$_noteLength/$_maxLength',
        errorText: _noteLength > _maxLength ? 'The note is too long' : null,
      ),
    ),
  );
}
