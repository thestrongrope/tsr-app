import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/api_datetime.dart';
import '../models/syllabus_copies.dart';

/// One hard copy request, on the teacher's screen and on the Manage screen,
/// with the [actions] an open one allows there.
class CopyRequestCard extends StatelessWidget {
  const CopyRequestCard({
    super.key,
    required this.request,
    this.showClass = false,
    this.actions = const [],
  });

  final CopyRequest request;

  /// Whether to name the class and its teacher: the teacher's screen is of one
  /// class already.
  final bool showClass;
  final List<Widget> actions;

  @override
  Widget build(BuildContext context) {
    final r = request;
    final theme = Theme.of(context);
    final muted = theme.textTheme.bodySmall?.copyWith(
      color: AppTheme.mediumText,
    );
    final classLine = [
      r.classCode,
      r.level,
      r.teacher,
    ].where((p) => p.isNotEmpty).join(' · ');

    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: Text(
                    r.subject,
                    style: theme.textTheme.titleSmall?.copyWith(
                      fontWeight: FontWeight.bold,
                    ),
                  ),
                ),
                Chip(
                  label: Text(copyRequestStatusLabel(r.status)),
                  visualDensity: VisualDensity.compact,
                ),
              ],
            ),
            if (showClass) Text(classLine),
            Text(copiesLabel(r.copies)),
            if (r.note.isNotEmpty) Text('Note: ${r.note}'),
            const SizedBox(height: 4),
            Text(_event('Asked', r.requestedBy, r.requestedAt), style: muted),
            if (r.closedAt.isNotEmpty)
              Text(
                _event(
                  copyRequestStatusLabel(r.status),
                  r.closedBy,
                  r.closedAt,
                ),
                style: muted,
              ),
            if (r.closingNote.isNotEmpty) Text('Reply: ${r.closingNote}'),
            if (r.isOpen && actions.isNotEmpty) ...[
              const SizedBox(height: 8),
              Wrap(spacing: 8, runSpacing: 8, children: actions),
            ],
          ],
        ),
      ),
    );
  }

  /// "Fulfilled by Ali on 2026-12-28 10:15"; without the name when the person's
  /// account is gone.
  String _event(String what, String who, String at) =>
      '$what${who.isEmpty ? '' : ' by $who'} on ${formatApiLocalDateTime(at)}';
}
