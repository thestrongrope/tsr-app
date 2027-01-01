import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../event_calendar/calendar_view_data.dart';
import '../../event_calendar/class_times.dart';
import '../models/meeting.dart';
import '../screens/meeting_screen.dart';

/// When a meeting starts, in the phone's time.
String meetingWhen(MeetingSummary meeting) =>
    DateFormat('EEEE d MMMM y, h:mm a').format(phoneTime(meeting.startsAt));

/// One meeting in a list; a tap opens it.
class MeetingTile extends StatelessWidget {
  const MeetingTile(this.meeting, {super.key});

  final MeetingSummary meeting;

  @override
  Widget build(BuildContext context) {
    final look = meetingLookOf(meeting);
    return ListTile(
      key: ValueKey('meeting-${meeting.id}'),
      contentPadding: EdgeInsets.zero,
      leading: Icon(look.icon, color: look.color),
      title: Text(
        meetingWhen(meeting),
        style: titleStyle(look, Theme.of(context).textTheme.bodyLarge),
      ),
      subtitle: Text(
        look.label,
        style: const TextStyle(color: AppTheme.mediumText),
      ),
      onTap: () => Navigator.of(context).push(
        MaterialPageRoute<void>(builder: (_) => MeetingScreen(id: meeting.id)),
      ),
    );
  }
}
