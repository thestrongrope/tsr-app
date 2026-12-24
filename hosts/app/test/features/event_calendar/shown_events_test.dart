import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/hijri_date.dart';
import 'package:the_strong_rope/features/event_calendar/shown_events.dart';

import 'sample.dart';

const _one = 'example-one';
const _two = 'example-two';

void main() {
  final sample = sampleCalendar();
  final calendars = sample.calendars;

  CalendarChoices choices(
    List<String> followed, {
    String? main,
    List<MonthShift> shifts = const [],
  }) => resolveChoices(
    calendars,
    CalendarChoices(followed: followed, main: main, shifts: shifts),
  );

  List<ShownEvent> shown(CalendarChoices with_) =>
      shownEvents(sample.events, calendars, with_);

  /// "day month: calendars" for each time the event shows.
  List<String> of(String letter, CalendarChoices with_) => [
    for (final s in shown(with_))
      if (s.event.id == 'example-$letter')
        '${s.date.day}/${s.date.month} '
            '${s.sources.map((source) => source.calendar.id).join('+')}',
  ];

  HijriDate? mainDay(CalendarChoices with_, int month, int day) =>
      hijriDateOf(DateTime(2027, month, day), mainStarts(calendars, with_));

  test('TC-CAL-R33-01 no choices gives the default set', () {
    final resolved = resolveChoices(calendars, null);
    expect(resolved.followed, ['tsr', _one]);
    expect(resolved.main, _one);
  });

  test('TC-CAL-R33-02 none of the followed ids offered gives the default', () {
    final resolved = choices(['gone'], main: 'gone');
    expect(resolved.followed, ['tsr', _one]);
    expect(resolved.main, _one);
  });

  test('TC-CAL-R34-01 the chosen main calendar, and its number', () {
    final first = choices([_one, _two], main: _one);
    final second = choices([_one, _two], main: _two);
    expect(second.main, _two);
    expect(mainDay(first, 6, 7), const HijriDate(1449, 1, 2));
    expect(mainDay(second, 6, 7), const HijriDate(1449, 1, 1));
  });

  test('TC-CAL-R5-03 another followed calendar never fills the main one\'s '
      'gap', () {
    expect(mainDay(choices([_one, _two], main: _one), 8, 4), isNull);
  });

  test('TC-CAL-R34-02 a main no longer followed or offered falls back to the '
      'first followed printed one in the published order', () {
    expect(choices(['tsr', _two, 'example-three'], main: _one).main, _two);
    expect(choices([_two, _one], main: 'gone').main, _one);
    expect(choices([_one], main: 'tsr').main, _one);
  });

  test('TC-CAL-R34-03 no printed calendar followed: no Hijri dates', () {
    final only = choices(['tsr']);
    expect(only.followed, ['tsr']);
    expect(only.main, isNull);
    expect(mainStarts(calendars, only), isEmpty);
  });

  test('TC-CAL-R32-01 only followed calendars\' events', () {
    expect(shown(choices(['tsr'])).map((s) => s.event.id), [
      'example-quiz-a',
      'example-gathering-a',
    ]);
    expect(of('occasion-b', choices([_two])), isEmpty);
    expect(of('quiz-a', choices([_one])), isEmpty);
  });

  test('TC-CAL-R35-01 the same date once with both names', () {
    final both = choices([_two, _one]);
    expect(of('occasion-a', both), ['20/4 $_one+$_two']);
  });

  test('TC-CAL-R35-02 a day apart twice, each with its name', () {
    expect(of('occasion-c', choices([_one, _two])), [
      '15/6 $_one',
      '16/6 $_two',
    ]);
    expect(of('occasion-e', choices([_one])), ['20/7 $_one', '21/7 $_one']);
  });

  test('events are in date order', () {
    final dates = [
      for (final s in shown(choices([_one, _two, 'tsr']))) s.date,
    ];
    expect(dates, [...dates]..sort());
  });

  const muharramLater = MonthShift(_one, 1449, 1, 1);

  test('TC-CAL-R36-01 +1 and -1 move the start and that month\'s '
      'occasions', () {
    final later = choices([_one], shifts: [muharramLater]);
    expect(mainDay(later, 6, 7), const HijriDate(1449, 1, 1));
    expect(of('occasion-c', later), ['16/6 $_one']);
    final moved = shown(
      later,
    ).singleWhere((s) => s.event.id == 'example-occasion-c');
    expect(moved.sources.single.printed, DateTime.utc(2027, 6, 15));
    expect(moved.moved, isTrue);

    final earlier = choices([_one], shifts: [MonthShift(_one, 1449, 1, -1)]);
    expect(mainDay(earlier, 6, 5), const HijriDate(1449, 1, 1));
    expect(of('occasion-c', earlier), ['14/6 $_one']);
  });

  test('TC-CAL-R36-02 a night-before occasion stays a day early', () {
    final later = choices([_one], shifts: [MonthShift(_one, 1448, 12, 1)]);
    expect(of('occasion-b', later), ['17/5 $_one']);
    expect(mainDay(later, 5, 17), const HijriDate(1448, 12, 9));
  });

  test('TC-CAL-R36-03 other months, the other calendar, TSR events stay', () {
    final later = choices(
      ['tsr', _one, _two],
      shifts: [muharramLater, MonthShift(_one, 1449, 2, 1)],
    );
    expect(of('occasion-a', later), ['20/4 $_one+$_two']);
    expect(of('quiz-a', later), ['20/6 tsr']);
    expect(of('gathering-a', later), ['10/7 tsr']);
  });

  test('TC-CAL-R36-04 two calendars meet on one date after a shift', () {
    final later = choices([_one, _two], shifts: [muharramLater]);
    expect(of('occasion-c', later), ['16/6 $_one+$_two']);
    final met = shown(
      later,
    ).singleWhere((s) => s.event.id == 'example-occasion-c');
    expect(met.sources.map((s) => s.printed.day), [15, 16]);
  });

  test('TC-CAL-R36-05 changing main leaves the shift on its own '
      'calendar', () {
    final later = choices([_one, _two], main: _two, shifts: [muharramLater]);
    expect(mainDay(later, 6, 7), const HijriDate(1449, 1, 1));
    expect(mainDay(later, 6, 6), isNot(const HijriDate(1449, 1, 1)));
    expect(of('occasion-c', later), ['16/6 $_one+$_two']);
  });

  test('TC-CAL-R36-06 a shift never makes a day 31', () {
    // 1448/12 a day later leaves month 11 one day too long on 8 May.
    final later = choices([_one], shifts: [MonthShift(_one, 1448, 12, 1)]);
    expect(mainDay(later, 5, 7), const HijriDate(1448, 11, 30));
    expect(mainDay(later, 5, 8), isNull);
  });

  test('a calendar with no month start still moves its occasions', () {
    final later = choices(
      ['example-three'],
      shifts: [MonthShift('example-three', 1449, 4, 1)],
    );
    expect(of('occasion-f', later), ['10/9 example-three']);
  });

  test('a shift of a month in one year leaves the same month of the next', () {
    final twoYears = [
      OfferedCalendar(
        id: _one,
        name: 'One',
        kind: CalendarKind.printed,
        followedByDefault: true,
        monthStarts: [
          HijriMonthStart(1449, 1, DateTime.utc(2027, 6, 6)),
          HijriMonthStart(1450, 1, DateTime.utc(2028, 5, 26)),
        ],
      ),
    ];
    final events = [
      for (final (year, date) in [
        (1449, DateTime.utc(2027, 6, 15)),
        (1450, DateTime.utc(2028, 6, 4)),
      ])
        ListedEvent(
          id: '$year',
          title: 'Example',
          kind: EventKind.occasion,
          hijri: HijriDate(year, 1, 10),
          dates: [EventDate(_one, date)],
        ),
    ];
    const next = MonthShift(_one, 1450, 1, -1);

    var saved = withShift(twoYears, null, muharramLater);
    final resolved = resolveChoices(twoYears, saved);
    expect(shownEvents(events, twoYears, resolved).map((s) => s.date), [
      DateTime.utc(2027, 6, 16),
      DateTime.utc(2028, 6, 4),
    ]);
    expect(mainStarts(twoYears, resolved).map((s) => s.startsOn), [
      DateTime.utc(2027, 6, 7),
      DateTime.utc(2028, 5, 26),
    ]);

    saved = withShift(twoYears, saved, next);
    saved = withShift(twoYears, saved, MonthShift(_one, 1449, 1, 0));
    expect(saved.shifts, [next]);
  });

  group('changing choices', () {
    CalendarChoices follow(CalendarChoices? saved, String id, bool on) =>
        withFollowed(calendars, saved, id, on: on);

    test('TC-CAL-R33-03 a first save that only shifts a month also writes '
        'the default followed and main', () {
      final saved = withShift(calendars, null, muharramLater);
      expect(saved.followed, ['tsr', _one]);
      expect(saved.main, _one);
      expect(saved.shifts, [muharramLater]);
    });

    test('a shift replaces its own entry; as printed removes it', () {
      var saved = withShift(calendars, null, muharramLater);
      saved = withShift(calendars, saved, MonthShift(_one, 1449, 1, -1));
      expect(saved.shifts, [const MonthShift(_one, 1449, 1, -1)]);
      saved = withShift(calendars, saved, MonthShift(_one, 1449, 1, 0));
      expect(saved.shifts, isEmpty);
    });

    test('ids no longer offered are kept', () {
      const old = CalendarChoices(
        followed: ['gone'],
        main: 'gone',
        shifts: [MonthShift('gone', 1449, 1, 1)],
      );
      final added = follow(old, _two, true);
      expect(added.followed, ['tsr', _one, _two, 'gone']);
      expect(added.shifts, old.shifts);
    });

    test('a first choice after every followed calendar was withdrawn saves '
        'the default followed and main', () {
      const old = CalendarChoices(followed: ['gone'], main: 'gone', shifts: []);
      for (final saved in [
        withShift(calendars, old, muharramLater),
        withMain(calendars, old, _one),
      ]) {
        expect(saved.followed, ['tsr', _one, 'gone']);
        expect(saved.main, _one);
      }
      expect(follow(old, _two, true).main, _one);
    });

    test('a main calendar that is gone is kept while a followed one is still '
        'offered', () {
      const old = CalendarChoices(
        followed: [_one, 'gone'],
        main: 'gone',
        shifts: [],
      );
      final saved = withShift(calendars, old, muharramLater);
      expect(saved.followed, [_one, 'gone']);
      expect(saved.main, 'gone');
    });

    test('TC-CAL-R32-02 the last offered calendar cannot be turned off', () {
      final tsrOnly = follow(null, _one, false);
      expect(tsrOnly.followed, ['tsr']);
      expect(() => follow(tsrOnly, 'tsr', false), throwsStateError);
    });

    test('a main calendar must be a followed printed one', () {
      final saved = follow(null, _two, true);
      expect(withMain(calendars, saved, _two).main, _two);
      for (final id in ['tsr', 'example-three', 'gone']) {
        expect(() => withMain(calendars, saved, id), throwsArgumentError);
      }
    });

    test('a shift is one day, of a followed printed calendar', () {
      for (final shift in const [
        MonthShift(_one, 1449, 1, 2),
        MonthShift(_two, 1449, 1, 1),
        MonthShift('tsr', 1449, 1, 1),
      ]) {
        expect(() => withShift(calendars, null, shift), throwsArgumentError);
      }
    });

    test('an id that is not offered cannot be followed', () {
      expect(() => follow(null, 'gone', true), throwsArgumentError);
      expect(
        () => withFollowed(const [], null, 'tsr', on: true),
        throwsArgumentError,
      );
    });
  });
}
