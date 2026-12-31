// A run of the history (621) in words, and the address that runs it again.

import 'package:flutter/material.dart';

import '../../../core/router/route_config.dart';
import '../models/report_history.dart';
import '../models/saved_report.dart';

const opensOnTodaysFigures = 'Opening one runs it again on today\'s figures.';

/// "Ladies · BILAL · Mumbai · search "sm"", or null without a filter.
String? runFiltersText(ReportRun run) {
  final gender = run.gender;
  final filters = [
    if (gender != null) savedGenderName(gender),
    ?run.level,
    ?run.country,
    ?run.city,
    if (run.search != null) 'search "${run.search}"',
  ];
  return filters.isEmpty ? null : filters.join(' · ');
}

/// The days chosen, "Usual period" where none were, or null for a report
/// without a period.
String? runDatesText(ReportRun run) {
  final from = run.from;
  final to = run.to;
  if (from == null || to == null) return null;
  if (!run.datesChosen) return 'Usual period';
  return '${formatSavedDay(from)} to ${formatSavedDay(to)}';
}

String runSource(String? app) => app ?? 'TSR';

/// The report with the run's filters. Days are passed only where they were
/// chosen: the usual period is counted from today again. The run's search is
/// not in it: push it as `extra`.
String runAddress(String key, ReportRun? run) => AppRoutes.adminSavedReportPath(
  key,
  gender: run?.gender,
  level: run?.level,
  country: run?.country,
  city: run?.city,
  from: run?.datesChosen == true ? run?.from : null,
  to: run?.datesChosen == true ? run?.to : null,
);

/// Asks before something is removed; true only for Remove.
Future<bool> confirmRemove(
  BuildContext context, {
  required String title,
  required String text,
}) async {
  final yes = await showDialog<bool>(
    context: context,
    builder: (dialog) => AlertDialog(
      title: Text(title),
      content: Text(text),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(dialog).pop(false),
          child: const Text('Cancel'),
        ),
        TextButton(
          onPressed: () => Navigator.of(dialog).pop(true),
          child: const Text('Remove'),
        ),
      ],
    ),
  );
  return yes == true;
}
