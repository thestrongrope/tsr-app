import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/hijri_date.dart';
import 'package:timezone/data/latest_all.dart' as tzdata;
import 'package:timezone/timezone.dart' as tz;

import 'sample.dart';

void main() {
  setUpAll(tzdata.initializeTimeZones);

  final calendars = sampleCalendar().calendars;
  final one = calendars[1].monthStarts;
  final two = calendars[2].monthStarts;
  HijriDate? on(int year, int month, int day) =>
      hijriDateOf(DateTime(year, month, day), one);

  test('TC-CAL-R4-01 the first and last day of a month', () {
    expect(on(2027, 4, 8), const HijriDate(1448, 11, 1));
    expect(on(2027, 5, 7), const HijriDate(1448, 11, 30));
    expect(on(2027, 5, 8), const HijriDate(1448, 12, 1));
  });

  test('TC-CAL-R4-02 across a Hijri year change', () {
    expect(on(2027, 6, 5), const HijriDate(1448, 12, 29));
    expect(on(2027, 6, 6), const HijriDate(1449, 1, 1));
  });

  test('TC-CAL-R4-03 across a clock change no day is lost', () {
    final london = tz.getLocation('Europe/London');
    final march = [HijriMonthStart(1448, 10, DateTime.utc(2027, 3, 10))];
    // The clocks go forward on 28 Mar 2027.
    expect(
      hijriDateOf(tz.TZDateTime(london, 2027, 3, 29), march),
      const HijriDate(1448, 10, 20),
    );
    expect(
      hijriDateOf(tz.TZDateTime(london, 2027, 3, 28, 23, 30), march),
      const HijriDate(1448, 10, 19),
    );
  });

  test('takes the latest start whatever the order of the list', () {
    expect(
      hijriDateOf(DateTime(2027, 5, 8), one.reversed.toList()),
      const HijriDate(1448, 12, 1),
    );
  });

  test('TC-CAL-R5-01 before the first published start there is no date', () {
    expect(on(2027, 4, 7), isNull);
    expect(hijriDateOf(DateTime(2027, 4, 8), const []), isNull);
  });

  test('TC-CAL-R5-02 with the next start unknown, days 1 to 29 only', () {
    // Example one has 1449/2 from 6 Jul and nothing for month 3.
    expect(on(2027, 8, 3), const HijriDate(1449, 2, 29));
    expect(on(2027, 8, 4), isNull, reason: 'day 30, next start unknown');
    expect(on(2027, 8, 16), isNull, reason: 'an unpublished month');
    expect(on(2027, 9, 2), const HijriDate(1449, 4, 1));
    // Another calendar that has month 3 does not fill the gap.
    expect(hijriDateOf(DateTime(2027, 8, 4), two), const HijriDate(1449, 3, 1));
  });

  test('never a day over 30', () {
    final long = [
      HijriMonthStart(1449, 1, DateTime.utc(2027, 1, 1)),
      HijriMonthStart(1449, 2, DateTime.utc(2027, 2, 1)),
    ];
    expect(
      hijriDateOf(DateTime(2027, 1, 30), long),
      const HijriDate(1449, 1, 30),
    );
    expect(hijriDateOf(DateTime(2027, 1, 31), long), isNull);
  });

  test('TC-CAL-R6-01 an occasion printed a day early differs', () {
    const own = HijriDate(1448, 12, 10);
    expect(hijriDiffers(DateTime.utc(2027, 5, 16), own, one), isTrue);
    expect(hijriDiffers(DateTime.utc(2027, 5, 17), own, one), isFalse);
  });

  test('TC-CAL-R6-02 no own date or no computed date does not differ', () {
    expect(hijriDiffers(DateTime.utc(2027, 5, 16), null, one), isFalse);
    expect(
      hijriDiffers(
        DateTime.utc(2027, 8, 16),
        const HijriDate(1449, 3, 13),
        one,
      ),
      isFalse,
    );
  });
}
