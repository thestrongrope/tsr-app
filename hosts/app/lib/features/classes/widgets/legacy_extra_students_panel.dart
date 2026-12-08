import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../models/class_manage.dart';

/// The old free-text "extra students" of a class, read-only, with the button
/// that turns them into members: the web's "Legacy Extra Students (Readonly)"
/// panel. Shown only while the class still has the text.
class LegacyExtraStudentsPanel extends StatelessWidget {
  final ManagedClass info;
  final bool busy;
  final VoidCallback onMigrate;

  const LegacyExtraStudentsPanel({
    super.key,
    required this.info,
    required this.busy,
    required this.onMigrate,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Container(
      margin: const EdgeInsets.fromLTRB(
        AppTheme.spacingMD,
        0,
        AppTheme.spacingMD,
        AppTheme.spacingSM,
      ),
      padding: const EdgeInsets.all(AppTheme.spacingMD),
      decoration: BoxDecoration(
        color: Colors.amber.withValues(alpha: 0.15),
        borderRadius: BorderRadius.circular(AppTheme.radiusMD),
        border: Border.all(color: Colors.amber.shade700),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(Icons.archive_outlined, size: 18),
              const SizedBox(width: AppTheme.spacingSM),
              Expanded(
                child: Text(
                  'Legacy Extra Students (Readonly)',
                  style: theme.textTheme.titleSmall,
                ),
              ),
              Chip(
                label: Text('${info.legacyExtraStudentCount}'),
                visualDensity: VisualDensity.compact,
              ),
            ],
          ),
          const SizedBox(height: AppTheme.spacingXS),
          Text(
            'These students were added using the old system. Migrate them to '
            'turn them into proper student records with tokens and bring '
            'their attendance history across.',
            style: theme.textTheme.bodySmall,
          ),
          const SizedBox(height: AppTheme.spacingSM),
          Container(
            constraints: const BoxConstraints(maxHeight: 120),
            width: double.infinity,
            padding: const EdgeInsets.all(AppTheme.spacingSM),
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: BorderRadius.circular(AppTheme.radiusSM),
            ),
            child: SingleChildScrollView(
              child: SelectableText(
                info.extraStudents ?? '',
                style: const TextStyle(fontFamily: 'monospace', fontSize: 13),
              ),
            ),
          ),
          const SizedBox(height: AppTheme.spacingSM),
          Align(
            alignment: Alignment.centerRight,
            child: FilledButton(
              key: const Key('migrate-extra-students'),
              onPressed: busy ? null : onMigrate,
              child: Text(busy ? 'Migrating...' : 'Migrate Students'),
            ),
          ),
        ],
      ),
    );
  }
}
