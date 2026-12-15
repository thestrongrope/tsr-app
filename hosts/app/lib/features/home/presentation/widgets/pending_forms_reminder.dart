import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/theme/app_theme.dart';
import '../../models/pending_class_forms.dart';
import '../../providers/pending_forms_provider.dart';

/// One attention row per class of the member's with conduction forms pending
/// (issue 329); a tap opens that class's conduction forms. Nothing while it
/// loads, when nothing is pending, or when the call fails: Home must never be
/// the place this failure shows up.
class PendingFormsReminder extends ConsumerWidget {
  const PendingFormsReminder({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final items = ref.watch(pendingFormsProvider).asData?.value;
    if (items == null || items.isEmpty) return const SizedBox.shrink();
    return Column(children: [for (final item in items) _Row(item: item)]);
  }
}

class _Row extends StatelessWidget {
  const _Row({required this.item});

  final PendingClassForms item;

  @override
  Widget build(BuildContext context) {
    const colour = AppTheme.warningStrong;
    final noun = item.formsPending == 1 ? 'form' : 'forms';
    return Padding(
      padding: const EdgeInsets.only(
        left: AppTheme.screenPadding,
        right: AppTheme.screenPadding,
        top: AppTheme.spacingMD,
      ),
      child: Material(
        color: colour.withValues(alpha: 0.12),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(AppTheme.radiusLG),
          side: const BorderSide(color: colour, width: 1.5),
        ),
        clipBehavior: Clip.antiAlias,
        child: ListTile(
          leading: const Icon(
            Icons.notification_important_rounded,
            color: colour,
          ),
          title: Text(
            '${item.code}: ${item.formsPending} $noun pending',
            style: const TextStyle(
              color: AppTheme.darkText,
              fontWeight: FontWeight.w600,
            ),
          ),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.push('/classes/${item.classId}/conduction'),
        ),
      ),
    );
  }
}
