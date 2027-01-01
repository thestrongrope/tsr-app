import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../teams/models/teams.dart';
import '../../teams/widgets/teams_widgets.dart';
import '../models/meeting_report.dart';

/// A day of the report, as "8 February 2027".
String reportDay(String date) =>
    DateFormat('d MMMM y').format(DateTime.parse(date));

String _standing(ReportEntry entry) => switch (entry.state) {
  ReportState.overdue =>
    entry.overdueDays == 1
        ? 'Overdue by 1 day'
        : 'Overdue by ${entry.overdueDays} days',
  ReportState.onTime => 'On time',
  _ => Rhythm.labelOf(entry.rhythm),
};

/// What the report says beside one team or group.
class ReportLines extends StatelessWidget {
  const ReportLines(this.entry, {super.key, this.showSide = true});

  final ReportEntry entry;
  final bool showSide;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      CardName(entry.name),
      Text(
        [
          entry.kind.label,
          if (showSide) sideLabel(entry.gender),
          Rhythm.labelOf(entry.rhythm),
        ].join(' · '),
      ),
      Text(
        _standing(entry),
        style: entry.state == ReportState.overdue
            ? const TextStyle(
                color: AppTheme.errorRed,
                fontWeight: FontWeight.bold,
              )
            : null,
      ),
      Text(
        entry.lastHeld == null
            ? 'No meeting recorded'
            : 'Last met ${reportDay(entry.lastHeld!)}',
      ),
      if (entry.next case final next?) Text('Next: ${reportDay(next)}'),
      if (entry.waiting > 0) Text('${entry.waiting} waiting to be recorded'),
      if (entry.cancelledReason case final reason?)
        Text('Last one cancelled: $reason'),
    ],
  );
}
