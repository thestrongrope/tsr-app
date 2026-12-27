import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart';

import '../../../core/layout/width_class.dart';
import '../../../core/utils/api_datetime.dart';
import '../../reports/models/conduction_report.dart' show WeekStatus;
import '../../reports/models/weekly_report.dart';
import '../../reports/widgets/weekly_cards.dart';
import '../../reports/widgets/weekly_grid.dart';
import '../models/saved_report.dart';

/// A report with a column for each week (504): every week in one grid on a wide
/// window, otherwise one week at a time, the last one first. The columns before
/// the weeks are the class, its level and its teacher.
class SavedWeeks extends ConsumerStatefulWidget {
  const SavedWeeks({super.key, required this.report});

  final SavedReport report;

  @override
  ConsumerState<SavedWeeks> createState() => _SavedWeeksState();
}

class _SavedWeeksState extends ConsumerState<SavedWeeks> {
  /// The first day of the week on show; null, or a day of another period, is
  /// the last week.
  String? _from;

  @override
  Widget build(BuildContext context) {
    final columns = [
      for (final c in widget.report.columns)
        if (c.kind == SavedColumnKind.week) c,
    ];
    final classes = _classes(widget.report);
    if (isWideLayout(context, ref)) {
      return WeeklyGrid(
        weeks: [for (final c in columns) _week(c)],
        classes: classes,
      );
    }

    final chosen = columns.indexWhere((c) => c.from == _from);
    final index = chosen >= 0 ? chosen : columns.length - 1;
    final shown = columns[index];
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        WeekStepper(
          label: _week(shown).month,
          range: '${formatSavedDay(shown.from)} to ${formatSavedDay(shown.to)}',
          onPrevious: index == 0
              ? null
              : () => setState(() => _from = columns[index - 1].from),
          onNext: index == columns.length - 1
              ? null
              : () => setState(() => _from = columns[index + 1].from),
        ),
        const SizedBox(height: 12),
        for (final c in classes)
          ClassWeekCard(summary: c, cell: c.weeks[index]),
      ],
    );
  }
}

/// A week under its month and its first day.
WeeklyWeek _week(SavedColumn column) {
  final day = parseApiDay(column.from);
  return WeeklyWeek(
    month: day == null ? '' : DateFormat('MMM-y').format(day),
    label: day == null ? column.label : DateFormat('d MMM').format(day),
    from: column.from,
    to: column.to,
  );
}

List<WeeklyClass> _classes(SavedReport report) {
  final columns = report.columns;
  String text(SavedRow row, String key) {
    final at = columns.indexWhere((c) => c.key == key);
    final cell = at < 0 ? null : row.cells[at];
    return cell == null ? '' : '$cell';
  }

  return [
    for (final row in report.rows)
      WeeklyClass(
        classId: row.id,
        className: text(row, 'class'),
        level: text(row, 'level'),
        teacher: text(row, 'teacher'),
        weeks: [
          for (var i = 0; i < columns.length; i++)
            if (columns[i].kind == SavedColumnKind.week) _cell(row.cells[i]),
        ],
      ),
  ];
}

/// How many times the class was held; 0 is not held, nothing is no form.
WeeklyCell _cell(Object? held) => switch (held) {
  final int times when times > 0 => WeeklyCell(
    status: WeekStatus.held,
    sessions: times,
  ),
  int() => const WeeklyCell(status: WeekStatus.notHeld, sessions: 0),
  _ => const WeeklyCell(status: WeekStatus.notFilled, sessions: 0),
};
