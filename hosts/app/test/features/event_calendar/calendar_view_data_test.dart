import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_view_data.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';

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

  test('TC-CAL-R61-02 offers a calendar only when none followed has a date and '
      'another has', () {
    List<String> offers(List<String> followed, DateTime month) => [
      for (final c in CalendarSnapshot(
        calendar,
        CalendarChoices(followed: followed, main: null, shifts: const []),
      ).offersFor(month))
        c.id,
    ];
    final june = DateTime.utc(2027, 6);

    expect(offers(['example-three'], june), ['example-one', 'example-two']);
    expect(offers(['example-one'], june), isEmpty);
    expect(offers(['example-one', 'example-three'], june), isEmpty);
    expect(offers(['tsr'], june), isEmpty);
    expect(offers(['example-three'], DateTime.utc(2030, 6)), isEmpty);
  });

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

  // A shift can carry a month's start into the neighbouring English month.
  for (final (name, printed, days) in [
    ('later', DateTime.utc(2027, 6, 30), 1),
    ('earlier', DateTime.utc(2027, 7, 1), -1),
  ]) {
    test('a start moved a day $name across the English month shows in both '
        'months and in no other', () {
      final shift = MonthShift('one', 1449, 1, days);
      final data = CalendarSnapshot(
        EventCalendar(
          fetchedAt: DateTime.utc(2027),
          calendars: [
            OfferedCalendar(
              id: 'one',
              name: 'One',
              kind: CalendarKind.printed,
              followedByDefault: true,
              monthStarts: [HijriMonthStart(1449, 1, printed)],
            ),
          ],
          events: const [],
          classes: const [],
        ),
        CalendarChoices(followed: const ['one'], main: 'one', shifts: [shift]),
      );
      List<MonthShift> inMonth(int month) =>
          data.shiftsIn(DateTime.utc(2027, month));

      expect(inMonth(6), [shift]);
      expect(inMonth(7), [shift]);
      expect(inMonth(5), isEmpty);
      expect(inMonth(8), isEmpty);
    });
  }

  test('names each of the twelve Hijri months', () {
    expect(hijriText(1448, 9, 1), '1 Ramadan 1448');
    expect(hijriMonthName(1), 'Muharram');
    expect(hijriMonthName(12), 'Dhu al-Hijjah');
  });
}
