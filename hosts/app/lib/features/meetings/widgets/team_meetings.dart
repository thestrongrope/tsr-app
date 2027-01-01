import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/theme/app_theme.dart';
import '../../event_calendar/event_calendar_provider.dart';
import '../models/meeting.dart';
import '../providers/meetings_provider.dart';
import '../screens/meeting_form_screen.dart';
import 'meeting_tile.dart';

/// The coming meetings shown on one card; the calendar has the rest.
const _comingShown = 4;

/// The meetings of one team or group on its card: those waiting to be
/// recorded, the coming ones and, where allowed, a button to schedule.
class TeamMeetings extends ConsumerWidget {
  const TeamMeetings({
    super.key,
    this.teamId,
    this.groupId,
    required this.name,
    required this.canSchedule,
  });

  final int? teamId;
  final int? groupId;
  final String name;
  final bool canSchedule;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    // A failure is said once, by the screen.
    final all =
        ref.watch(myMeetingsProvider).asData?.value ?? const <MeetingSummary>[];
    final now = ref.watch(eventCalendarClockProvider)();
    final mine = [
      for (final m in all)
        if (m.teamId == teamId && m.groupId == groupId) m,
    ];
    final waiting = [
      for (final m in mine)
        if (m.waiting) m,
    ];
    final coming = [
      for (final m in mine)
        if (!m.held && m.startsAt.add(m.length).isAfter(now)) m,
    ].take(_comingShown).toList();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        ..._list(context, 'Waiting to be recorded', waiting),
        ..._list(context, 'Coming meetings', coming),
        if (canSchedule) ...[
          const SizedBox(height: AppTheme.spacingSM),
          OutlinedButton.icon(
            key: ValueKey(
              teamId != null
                  ? 'schedule-team-$teamId'
                  : 'schedule-group-$groupId',
            ),
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) => MeetingFormScreen(
                  teamId: teamId,
                  groupId: groupId,
                  name: name,
                ),
              ),
            ),
            icon: const Icon(Icons.add),
            label: const Text('Schedule a meeting'),
          ),
        ],
      ],
    );
  }

  List<Widget> _list(
    BuildContext context,
    String title,
    List<MeetingSummary> meetings,
  ) => [
    if (meetings.isNotEmpty) ...[
      const SizedBox(height: AppTheme.spacingSM),
      Semantics(
        header: true,
        child: Text(title, style: Theme.of(context).textTheme.titleSmall),
      ),
      for (final meeting in meetings) MeetingTile(meeting),
    ],
  ];
}
