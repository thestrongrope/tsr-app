import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/theme/app_theme.dart';
import '../../../../core/utils/api_datetime.dart';
import '../../models/pending_class_forms.dart';
import '../../models/pending_mcq.dart';
import '../../providers/pending_forms_provider.dart';

/// One attention row per class of the member's with conduction forms pending,
/// then one per recent MCQ some students have not attempted (issue 329); a tap
/// opens that class's conduction forms, or that MCQ's scores. Nothing while it
/// loads, when nothing is pending, or when the call fails: Home must never be
/// the place this failure shows up.
class PendingFormsReminder extends ConsumerWidget {
  const PendingFormsReminder({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final pending = ref.watch(pendingFormsProvider).asData?.value;
    if (pending == null || pending.isEmpty) return const SizedBox.shrink();
    return Column(
      children: [
        for (final form in pending.forms) _formRow(context, form),
        for (final mcq in pending.mcqs) _mcqRow(context, mcq),
      ],
    );
  }

  Widget _formRow(BuildContext context, PendingClassForms form) {
    final noun = form.formsPending == 1 ? 'form' : 'forms';
    return _Row(
      text: '${form.code}: ${form.formsPending} $noun pending',
      dates: form.dates.isEmpty
          ? null
          : form.dates.map(formatDayMonth).join(', '),
      route: '/classes/${form.classId}/conduction',
    );
  }

  Widget _mcqRow(BuildContext context, PendingMcq mcq) {
    final noun = mcq.notAttempted == 1 ? 'student has' : 'students have';
    return _Row(
      text: '${mcq.code}: ${mcq.name}: ${mcq.notAttempted} $noun not attempted',
      route: '/classes/${mcq.classId}/mcq/manage/${mcq.quizId}/scores',
    );
  }
}

class _Row extends StatelessWidget {
  const _Row({required this.text, required this.route, this.dates});

  final String text;
  final String? dates;
  final String route;

  @override
  Widget build(BuildContext context) {
    const colour = AppTheme.warningStrong;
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
            text,
            style: const TextStyle(
              color: AppTheme.darkText,
              fontWeight: FontWeight.w600,
            ),
          ),
          subtitle: dates == null
              ? null
              : Text(dates!, style: const TextStyle(color: AppTheme.darkText)),
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.push(route),
        ),
      ),
    );
  }
}
