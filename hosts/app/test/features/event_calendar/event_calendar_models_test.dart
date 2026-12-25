import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';

import 'sample.dart';

void main() {
  test('TC-CAL-R54-01 only a known mark on an occasion counts', () {
    EventMark? mark(Map<String, Object?> fields) => ListedEvent.fromJson({
      'id': 'x',
      'title': 'Martyrdom of nobody',
      'kind': 'occasion',
      'hijri': null,
      'dates': const <Object?>[],
      ...fields,
    }).mark;

    expect(mark({'mark': 'celebration'}), EventMark.celebration);
    expect(mark({'mark': 'mourning'}), EventMark.mourning);
    expect(mark({}), isNull);
    expect(mark({'mark': null}), isNull);
    expect(mark({'mark': 'example-unknown'}), isNull);
    expect(mark({'mark': 1}), isNull);
    expect(mark({'mark': 'mourning', 'kind': 'quiz'}), isNull);
  });

  test('reads the sample; an unknown kind is a plain event', () {
    final calendar = sampleCalendar();
    expect(calendar.calendars.map((c) => c.id), [
      'tsr',
      'example-one',
      'example-two',
      'example-three',
    ]);
    expect(calendar.calendars.first.kind, CalendarKind.tsr);
    expect(calendar.calendars[1].kind, CalendarKind.printed);
    expect(calendar.calendars[1].followedByDefault, isTrue);
    expect(calendar.calendars[1].monthStarts, hasLength(5));
    expect(calendar.events, hasLength(8));
    final gathering = calendar.events.singleWhere(
      (e) => e.id == 'example-gathering-a',
    );
    expect(gathering.kind, EventKind.event);
    expect(
      calendar.events.singleWhere((e) => e.id == 'example-quiz-a').hijri,
      isNull,
    );
  });

  test('ignores unknown fields; an unknown calendar kind is like tsr', () {
    final calendar = EventCalendar.fromAnswer(
      {
        'later': true,
        'calendars': [
          {
            'id': 'r',
            'name': 'Regional',
            'kind': 'regional',
            'followedByDefault': false,
            'monthStarts': <Object?>[],
            'x': 1,
          },
        ],
        'events': [
          {
            'id': 'a',
            'title': 'A',
            'kind': 'occasion',
            'hijri': null,
            'dates': [
              {'calendar': 'r', 'date': '2027-04-20', 'x': 1},
            ],
            'place': 'later',
          },
        ],
      },
      fetchedAt: DateTime.utc(2027),
      classes: const [],
    );
    expect(calendar.calendars.single.kind, CalendarKind.tsr);
    expect(calendar.events.single.title, 'A');
  });

  test('TC-CAL-R11-01 an all-day event is its published date', () {
    final date = sampleCalendar().events.first.dates.first.date;
    expect((date.year, date.month, date.day), (2027, 4, 20));
    expect(date.isUtc, isTrue);
  });
}
