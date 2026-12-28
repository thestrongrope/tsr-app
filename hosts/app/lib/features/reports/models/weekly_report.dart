// The weeks and classes the weekly grid and its cards draw (#569); the saved
// Weekly report fills them.

import 'conduction_report.dart' show WeekStatus;

/// One week of the range: Sunday to Saturday, labelled `Wk n` within its month.
class WeeklyWeek {
  const WeeklyWeek({
    required this.month,
    required this.label,
    required this.from,
    required this.to,
  });

  /// e.g. `Sep-2026`.
  final String month;
  final String label;

  /// `YYYY-MM-DD`, as the server sends them.
  final String from;
  final String to;
}

/// How a class's week went: held (how many times), not held or not filled.
class WeeklyCell {
  const WeeklyCell({required this.status, required this.sessions});

  final WeekStatus status;
  final int sessions;
}

class WeeklyClass {
  const WeeklyClass({
    required this.classId,
    required this.level,
    required this.className,
    required this.teacher,
    required this.weeks,
  });

  final int classId;
  final String level;
  final String className;
  final String teacher;

  /// One cell per week shown, in the same order.
  final List<WeeklyCell> weeks;
}
