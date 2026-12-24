import 'package:flutter/material.dart';
import 'package:intl/intl.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../classes/models/class_model.dart';
import '../../classes/models/class_schedule.dart';

/// What `GET /classes/{id}` answers for a deactivated class, read only (#382).
///
/// The class dashboard calls routes that stay closed for a deactivated class,
/// so this shows only what the one answer holds: no action of any kind.
class DeactivatedClassDetailsScreen extends StatelessWidget {
  const DeactivatedClassDetailsScreen({super.key, required this.classModel});

  final ClassModel classModel;

  static final _date = DateFormat('d MMM y');

  @override
  Widget build(BuildContext context) {
    final c = classModel;
    final rows = <String>[
      if (c.levelName != null && c.levelName!.isNotEmpty)
        'Level: ${c.levelName}',
      if (c.gender == 1) 'Gents' else if (c.gender == 2) 'Ladies',
      if (c.teacherName != null && c.teacherName!.isNotEmpty)
        'Teacher: ${c.teacherName}',
      if (c.format != null && c.format!.isNotEmpty) 'Format: ${c.format}',
      if (c.location != null && c.location!.isNotEmpty)
        'Location: ${c.location}',
      if (c.startedOn != null) 'Started ${_date.format(c.startedOn!)}',
    ];

    return Scaffold(
      appBar: AppBar(title: const Text('Deactivated class')),
      body: ContentWidthCap(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Text(c.name, style: Theme.of(context).textTheme.titleLarge),
            Text(
              c.code,
              style: Theme.of(
                context,
              ).textTheme.bodyMedium?.copyWith(color: AppTheme.mediumText),
            ),
            const SizedBox(height: 12),
            for (final row in rows) Text(row),
            if (c.schedules.isNotEmpty) ...[
              const SizedBox(height: 12),
              Text('Schedule', style: Theme.of(context).textTheme.titleSmall),
              for (final slot in c.schedules) Text(slot.fullSchedule),
            ],
          ],
        ),
      ),
    );
  }
}
