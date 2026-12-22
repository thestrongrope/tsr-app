import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_view_data.dart';

import 'sample.dart';

void main() {
  final calendar = sampleCalendar();
  final one = calendar.calendars[1];
  final three = calendar.calendars[3];

  List<(int, int)> months(
    DateTime today, [
    List<MonthShift> shifts = const [],
  ]) {
    return monthsToAdjust(one, calendar.events, shifts, today);
  }

  test('lists months with a start or an occasion from the current one on', () {
    expect(months(DateTime.utc(2027, 6, 15)), [
      (1449, 1),
      (1449, 2),
      (1449, 3),
      (1449, 4),
    ]);
  });

  test('a month ends where the next one starts', () {
    expect(months(DateTime.utc(2027, 7, 6)).first, (1449, 2));
  });

  test('a shifted month stays listed after it has passed', () {
    expect(
      months(DateTime.utc(2027, 9, 1), const [
        MonthShift('example-one', 1448, 11, 1),
      ]).first,
      (1448, 11),
    );
  });

  test('an occasion lists its month without a month start', () {
    expect(
      monthsToAdjust(
        three,
        calendar.events,
        const [],
        DateTime.utc(2027, 6, 15),
      ),
      [(1449, 4)],
    );
  });

  test('the period of a calendar is from its first to its last date', () {
    expect(coveredPeriod(calendar.events, 'example-three'), (
      DateTime.utc(2027, 9, 9),
      DateTime.utc(2027, 9, 9),
    ));
    expect(coveredPeriod(calendar.events, 'nobody'), isNull);
  });

  test('names each of the twelve Hijri months', () {
    expect(hijriText(1448, 9, 1), '1 Ramadan 1448');
    expect(hijriMonthName(1), 'Muharram');
    expect(hijriMonthName(12), 'Dhu al-Hijjah');
  });
}
