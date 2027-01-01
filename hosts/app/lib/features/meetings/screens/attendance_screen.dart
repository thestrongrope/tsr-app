import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_error_view.dart';
import '../../../core/widgets/app_section_header.dart';
import '../../../core/widgets/app_surface_card.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../teams/widgets/teams_widgets.dart';
import '../models/meeting.dart' show MeetingMark;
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
    for (final (index, meeting) in detail.meetings.indexed)
      _meeting(index, meeting),
  ];

  /// A held meeting opens to its people.
  static Widget _meeting(int index, ReportMeeting meeting) {
    final title = Text('${reportDay(meeting.date)}, ${meeting.time}');
    final subtitle = Text(switch (meeting.state) {
      'held' => 'Held',
      'cancelled' => 'Cancelled: ${meeting.reason ?? ''}',
      _ => 'Waiting to be recorded',
    });
    final people = meeting.people;
    if (people == null) {
      return ListTile(
        contentPadding: EdgeInsets.zero,
        title: title,
        subtitle: subtitle,
      );
    }
    return ExpansionTile(
      key: ValueKey('meeting-people-$index'),
      tilePadding: EdgeInsets.zero,
      childrenPadding: const EdgeInsets.only(left: AppTheme.spacingMD),
      expandedCrossAxisAlignment: CrossAxisAlignment.stretch,
      shape: const Border(),
      collapsedShape: const Border(),
      title: title,
      subtitle: subtitle,
      children: _byMark(people),
    );
  }

  /// The people under the words of the meeting's own screen.
  static List<Widget> _byMark(List<ReportAttendee> people) {
    if (people.isEmpty) return const [Text('Nobody is invited.')];
    String heading(ReportAttendee person) => person.represented
        ? 'Represented by a stand-in'
        : person.mark?.label ?? 'Not marked';
    return [
      for (final title in [
        MeetingMark.present.label,
        'Represented by a stand-in',
        MeetingMark.absent.label,
        MeetingMark.excused.label,
        'Not marked',
      ])
        if (people.any((p) => heading(p) == title)) ...[
          AppSectionHeader(title: title),
          for (final person in people.where((p) => heading(p) == title))
            ListTile(
              contentPadding: EdgeInsets.zero,
              dense: true,
              title: Text(person.name),
              subtitle: person.uninvited ? const Text('Came uninvited') : null,
            ),
        ],
    ];
  }

  static String _share(ReportShare person) => [
    if (person.of == 0)
      'No meetings to count'
    else
      'Present ${person.present} of ${person.of}',
    if (person.represented > 0) '${person.represented} by a stand-in',
    if (person.notMarked > 0) 'Not marked ${person.notMarked}',
  ].join(' · ');
}
