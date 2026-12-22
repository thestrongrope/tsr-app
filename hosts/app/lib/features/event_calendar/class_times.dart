import 'package:timezone/timezone.dart' as tz;

import '../classes/models/class_model.dart';
import '../classes/models/class_schedule.dart';
import 'event_calendar_models.dart';

class ClassTime {
  const ClassTime({
    required this.classId,
    required this.name,
    required this.at,
  });
  final int classId;
  final String name;

  /// Already in the phone's time.
  final DateTime at;
}

/// `tz.local` is UTC in this app, so a `TZDateTime.toLocal()` would be too.
DateTime phoneTime(DateTime instant) =>
    DateTime.fromMillisecondsSinceEpoch(instant.millisecondsSinceEpoch);

/// The classes the member teaches or attends.
List<ShownClass> shownClasses(List<ClassModel> classes) => [
  for (final cls in classes)
    if (!cls.isManaging)
      ShownClass(id: cls.id, name: cls.name, schedules: cls.schedules),
];

/// Every class time that falls, in the phone's time, on a day from [from] to
/// [to] inclusive, earliest first.
List<ClassTime> classTimesBetween(
  List<ShownClass> classes,
  DateTime from,
  DateTime to,
  DateTime Function(DateTime instant) toPhone,
) {
  final first = DateTime.utc(from.year, from.month, from.day);
  final last = DateTime.utc(to.year, to.month, to.day);
  final times = <ClassTime>[
    for (final cls in classes)
      for (final schedule in cls.schedules)
        for (final at in _weekly(schedule, first, last, toPhone))
          ClassTime(classId: cls.id, name: cls.name, at: at),
  ];
  return times..sort((a, b) => a.at.compareTo(b.at));
}

Iterable<DateTime> _weekly(
  ClassSchedule schedule,
  DateTime first,
  DateTime last,
  DateTime Function(DateTime instant) toPhone,
) sync* {
  final location = _locationFor(schedule);
  // A day each side: the schedule's day may be another day on the phone.
  final end = DateTime.utc(last.year, last.month, last.day + 1);
  var day = DateTime.utc(first.year, first.month, first.day - 1);
  for (; !day.isAfter(end); day = day.add(const Duration(days: 1))) {
    if (day.weekday % 7 != schedule.day % 7) continue;
    final at = toPhone(
      tz.TZDateTime(
        location,
        day.year,
        day.month,
        day.day,
        schedule.hour,
        schedule.minute,
      ),
    );
    final date = DateTime.utc(at.year, at.month, at.day);
    if (!date.isBefore(first) && !date.isAfter(last)) yield at;
  }
}

/// The same fallback as the class reminders: India time for a schedule with no
/// zone, or one the database does not know.
tz.Location _locationFor(ClassSchedule schedule) {
  final location = tz.timeZoneDatabase.locations[schedule.timezone];
  return location ?? tz.getLocation('Asia/Kolkata');
}
