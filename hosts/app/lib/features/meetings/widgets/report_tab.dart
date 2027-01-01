import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_empty_section.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../teams/widgets/teams_widgets.dart';
import '../models/meeting_report.dart';
import '../providers/meetings_provider.dart';
import '../screens/attendance_screen.dart';
import 'report_lines.dart';

/// HR's tab "Meetings": the overdue teams and groups, the longest first, then
/// those on time, then the others.
class ReportTab extends ConsumerWidget {
  const ReportTab({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final report = ref.watch(meetingReportProvider);
    return ListView(
      padding: withTabBarInset(
        context,
        const EdgeInsets.all(AppTheme.screenPadding),
      ),
      children: report.when(
        skipError: true,
        loading: () => const [TeamsLoading()],
        error: (e, _) => [
          AppErrorView(
            error: e,
            onRetry: () => ref.invalidate(meetingReportProvider),
          ),
        ],
        data: (data) => _content(context, data),
      ),
    );
  }

  List<Widget> _content(BuildContext context, MeetingReport report) {
    if (report.entries.isEmpty) {
      return const [
        AppEmptySection(
          icon: Icons.event_busy_outlined,
          message: 'No teams or groups yet.',
        ),
      ];
    }
    final showSide = report.genders.length > 1;
    return [
      for (final (title, shown) in [
        (
          'Overdue',
          report.entries.where((e) => e.state == ReportState.overdue),
        ),
        ('On time', report.entries.where((e) => e.state == ReportState.onTime)),
        (
          'Other',
          report.entries.where(
            (e) =>
                e.state != ReportState.overdue && e.state != ReportState.onTime,
          ),
        ),
      ])
        if (shown.isNotEmpty) ...[
          AppSectionHeader(title: title),
          const SizedBox(height: AppTheme.spacingSM),
          CardColumns(
            children: [
              for (final entry in shown) _card(context, entry, showSide),
            ],
          ),
        ],
    ];
  }

  Widget _card(BuildContext context, ReportEntry entry, bool showSide) =>
      Padding(
        padding: const EdgeInsets.only(bottom: AppTheme.spacingMD),
        child: AppSurfaceCard(
          key: ValueKey('report-${entry.kind.name}-${entry.id}'),
          onTap: () => Navigator.of(context).push(
            MaterialPageRoute<void>(
              builder: (_) => AttendanceScreen(
                kind: entry.kind,
                id: entry.id,
                name: entry.name,
              ),
            ),
          ),
          child: ReportLines(entry, showSide: showSide),
        ),
      );
}
