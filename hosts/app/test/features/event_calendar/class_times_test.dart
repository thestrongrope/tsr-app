import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/models/class_schedule.dart';
import 'package:the_strong_rope/features/event_calendar/class_times.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:timezone/data/latest_all.dart' as tzdata;
import 'package:timezone/timezone.dart' as tz;

ClassModel _class(int id, String? role) => ClassModel(
  id: id,
  code: 'C$id',
  name: 'Class $id',
  level: 1,
  gender: 1,
  status: 'active',
  role: role,
  schedules: const [ClassSchedule(day: 1, hour: 20, minute: 0)],
);

ShownClass _at(int day, int hour, {String? zone = 'Asia/Kolkata'}) =>
    ShownClass(
      id: 1,
      name: 'Class 1',
      schedules: [
        ClassSchedule(day: day, hour: hour, minute: 0, timezone: zone),
      ],
    );

DateTime Function(DateTime) _phoneIn(String zone) =>
    (instant) => tz.TZDateTime.from(instant, tz.getLocation(zone));

List<(int, int, int, int, int)> _parts(List<ClassTime> times) => [
  for (final t in times)
    (t.at.year, t.at.month, t.at.day, t.at.hour, t.at.minute),
];

void main() {
  setUpAll(tzdata.initializeTimeZones);
  // 5 Jan 2027 is a Tuesday.
  final jan5 = DateTime(2027, 1, 5);

  test('TC-CAL-R3-01 taught and attended are shown, managed are not', () {
    final shown = shownClasses([
      _class(1, 'conducting'),
      _class(2, 'attending'),
      _class(3, 'managing'),
      _class(4, null),
    ]);
    expect(shown.map((c) => c.id), [1, 2, 4]);
    expect(shown.first.name, 'Class 1');
    expect(shown.first.schedules.single.hour, 20);
  });

  test('TC-CAL-R3-02 days 0 and 7 are both Sunday', () {
    for (final day in [0, 7]) {
      final times = classTimesBetween(
        [_at(day, 10)],
        DateTime(2027, 1, 4),
        DateTime(2027, 1, 10),
        _phoneIn('Asia/Kolkata'),
      );
      expect(_parts(times), [(2027, 1, 10, 10, 0)], reason: 'day $day');
    }
  });

  test('every week in the range, both ends included, in time order', () {
    final times = classTimesBetween(
      [_at(2, 20), _at(2, 9)],
      jan5,
      DateTime(2027, 1, 12),
      _phoneIn('Asia/Kolkata'),
    );
    expect(_parts(times), [
      (2027, 1, 5, 9, 0),
      (2027, 1, 5, 20, 0),
      (2027, 1, 12, 9, 0),
      (2027, 1, 12, 20, 0),
    ]);
  });

  test('TC-CAL-R11-02 20:00 India on 5 Jan is 14:30 in London', () {
    final times = classTimesBetween(
      [_at(2, 20)],
      jan5,
      jan5,
      _phoneIn('Europe/London'),
    );
    expect(_parts(times), [(2027, 1, 5, 14, 30)]);
  });

  test('TC-CAL-R11-03 01:00 India falls on the day before in London', () {
    final times = classTimesBetween(
      [_at(3, 1)],
      jan5,
      jan5,
      _phoneIn('Europe/London'),
    );
    expect(_parts(times), [(2027, 1, 5, 19, 30)]);
  });

  test('a zone ahead moves a class to the next day', () {
    // Monday 20:00 in Chicago is Tuesday 07:30 in India.
    final times = classTimesBetween(
      [_at(1, 20, zone: 'America/Chicago')],
      jan5,
      jan5,
      _phoneIn('Asia/Kolkata'),
    );
    expect(_parts(times), [(2027, 1, 5, 7, 30)]);
  });

  test('a missing or unknown zone is India time', () {
    for (final zone in [null, '', 'Nowhere/Town']) {
      final times = classTimesBetween(
        [_at(2, 20, zone: zone)],
        jan5,
        jan5,
        _phoneIn('Europe/London'),
      );
      expect(_parts(times), [(2027, 1, 5, 14, 30)], reason: '$zone');
    }
  });

  test('the phone time is the instant in the device zone, not UTC', () {
    final instant = DateTime.utc(2027, 1, 5, 14, 30);
    final local = phoneTime(instant);
    expect(local.isUtc, isFalse);
    expect(local.millisecondsSinceEpoch, instant.millisecondsSinceEpoch);
  });
}
