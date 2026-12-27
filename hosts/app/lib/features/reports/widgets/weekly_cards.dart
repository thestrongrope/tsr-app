import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../models/weekly_report.dart';
import 'weekly_grid.dart';

/// One week at a time: the week on show between two arrows. An arrow without a
/// callback is off.
class WeekStepper extends StatelessWidget {
  const WeekStepper({
    super.key,
    required this.label,
    required this.range,
    required this.onPrevious,
    required this.onNext,
  });

  final String label;
  final String range;
  final VoidCallback? onPrevious;
  final VoidCallback? onNext;

  @override
  Widget build(BuildContext context) => Row(
    children: [
      IconButton(
        tooltip: 'Previous week',
        icon: const Icon(Icons.chevron_left),
        onPressed: onPrevious,
      ),
      Expanded(
        child: Column(
          children: [
            Text(label, style: Theme.of(context).textTheme.titleMedium),
            Text(
              range,
              style: Theme.of(
                context,
              ).textTheme.bodySmall?.copyWith(color: AppTheme.mediumText),
            ),
          ],
        ),
      ),
      IconButton(
        tooltip: 'Next week',
        icon: const Icon(Icons.chevron_right),
        onPressed: onNext,
      ),
    ],
  );
}

/// One class's result in the week on show.
class ClassWeekCard extends StatelessWidget {
  const ClassWeekCard({super.key, required this.summary, required this.cell});

  final WeeklyClass summary;
  final WeeklyCell cell;

  @override
  Widget build(BuildContext context) {
    final look = weekCellLook(cell);

    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: ListTile(
        title: Text('${summary.className} · ${summary.level}'),
        subtitle: summary.teacher.isEmpty ? null : Text(summary.teacher),
        trailing: Chip(
          label: Text(look.label),
          visualDensity: VisualDensity.compact,
          labelStyle: TextStyle(color: look.color, fontWeight: FontWeight.bold),
        ),
      ),
    );
  }
}
