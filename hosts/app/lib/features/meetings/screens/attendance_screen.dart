import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../teams/widgets/teams_widgets.dart';
import '../models/meeting_report.dart';
import '../providers/meetings_provider.dart';
import '../widgets/report_lines.dart';

/// One team's or group's meetings of the last 12 months and each person's share:
/// for HR, the team's coordinator and the group's lead.
class AttendanceScreen extends ConsumerWidget {
  const AttendanceScreen({
    super.key,
    required this.kind,
    required this.id,
    required this.name,
  });

  final ReportKind kind;
  final int id;
  final String name;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final of = (kind: kind, id: id);
    final report = ref.watch(meetingReportOfProvider(of));
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(name)),
      body: ContentWidthCap(
        child: ListView(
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
                onRetry: () => ref.invalidate(meetingReportOfProvider(of)),
              ),
            ],
            data: _content,
          ),
        ),
      ),
    );
  }

  List<Widget> _content(ReportDetail detail) => [
    SizedBox(
      width: double.infinity,
      child: AppSurfaceCard(child: ReportLines(detail.entry, showSide: false)),
    ),
    const SizedBox(height: AppTheme.spacingLG),
    const AppSectionHeader(title: 'Attendance, last 12 months'),
    const SizedBox(height: AppTheme.spacingSM),
    if (detail.people.isEmpty) const Text('No meeting has been recorded.'),
    for (final person in detail.people)
      ListTile(
        contentPadding: EdgeInsets.zero,
        title: Text(person.name),
        subtitle: Text(_share(person)),
      ),
    const SizedBox(height: AppTheme.spacingLG),
    const AppSectionHeader(title: 'Meetings, last 12 months'),
    const SizedBox(height: AppTheme.spacingSM),
    if (detail.meetings.isEmpty) const Text('No meetings.'),
    for (final meeting in detail.meetings)
      ListTile(
        contentPadding: EdgeInsets.zero,
        title: Text('${reportDay(meeting.date)}, ${meeting.time}'),
        subtitle: Text(switch (meeting.state) {
          'held' => 'Held',
          'cancelled' => 'Cancelled: ${meeting.reason ?? ''}',
          _ => 'Waiting to be recorded',
        }),
      ),
  ];

  static String _share(ReportShare person) => [
    if (person.of == 0)
      'No meetings to count'
    else
      'Present ${person.present} of ${person.of}',
    if (person.represented > 0) '${person.represented} by a stand-in',
    if (person.notMarked > 0) 'Not marked ${person.notMarked}',
  ].join(' · ');
}
