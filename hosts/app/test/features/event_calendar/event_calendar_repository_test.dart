import 'dart:async';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/models/class_schedule.dart';
import 'package:the_strong_rope/features/event_calendar/class_times.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_repository.dart';
import 'package:timezone/data/latest_all.dart' as tzdata;

import 'sample.dart';

const _class = ClassModel(
  id: 5,
  code: 'C5',
  name: 'Class 5',
  level: 1,
  gender: 1,
  status: 'active',
  role: 'attending',
  // 15:30 in India is the same day from Los Angeles to Auckland.
  schedules: [ClassSchedule(day: 2, hour: 15, minute: 30)],
);

Map<String, Object?> _answer(List<(String, String)> events) => {
  'calendars': [
    {
      'id': 'one',
      'name': 'One',
      'kind': 'printed',
      'followedByDefault': true,
      'monthStarts': <Object?>[],
    },
  ],
  'events': [
    for (final (id, date) in events)
      {
        'id': id,
        'title': id,
        'kind': 'occasion',
        'hijri': {'year': 1448, 'month': 8, 'day': 3},
        'dates': [
          {'calendar': 'one', 'date': date},
        ],
      },
  ],
};

void main() {
  late Box<dynamic> box;
  late DateTime now;
  late Map<String, Object?> answer;
  late List<ClassModel> classes;
  Object? calendarFailure;
  Object? classesFailure;
  var signedIn = true;

  setUpAll(tzdata.initializeTimeZones);

  setUp(() async {
    box = await Hive.openBox(AppConstants.cacheBoxKey, bytes: Uint8List(0));
    now = DateTime.utc(2027, 1, 1, 9);
    answer = sampleAnswer();
    classes = const [_class];
    calendarFailure = null;
    classesFailure = null;
    signedIn = true;
  });

  tearDown(Hive.close);

  EventCalendarRepository repository({
    int owner = 7,
    Future<Map<String, Object?>> Function()? fetch,
  }) => EventCalendarRepository(
    owner: owner,
    box: box,
    fetch:
        fetch ??
        () async {
          if (calendarFailure case final failure?) throw failure;
          return answer;
        },
    fetchMeetings: (_, _) async => const [],
    fetchClasses: () async {
      if (classesFailure case final failure?) throw failure;
      return classes;
    },
    clock: () => now,
    isCurrentOwner: () => signedIn,
  );

  test('a refresh saves one copy under the member key', () async {
    final fresh = await repository().refresh();
    expect(box.keys, ['event_calendar:7']);
    expect(fresh.fetchedAt, now);
    expect(fresh.events, hasLength(8));
    expect(fresh.classes.single.code, 'C5');
    expect(repository(owner: 8).read(), isNull);
  });

  test('TC-CAL-R9-01 yesterday\'s copy, with its date, offline', () async {
    final saved = now;
    await repository().refresh();
    now = now.add(const Duration(days: 1));
    calendarFailure = const ApiException('offline', 0);
    final offline = repository();
    await expectLater(offline.refresh(), throwsA(isA<ApiException>()));
    expect(offline.read()!.fetchedAt, saved);
    expect(offline.read()!.events, hasLength(8));
    expect(offline.read()!.calendars, hasLength(4));
  });

  test('TC-CAL-R9-02 still there after 8 days, class times too', () async {
    await repository().refresh();
    now = now.add(const Duration(days: 8));
    final saved = repository().read()!;
    final times = classTimesBetween(
      saved.classes,
      DateTime(2027, 1, 5),
      DateTime(2027, 1, 5),
      phoneTime,
    );
    expect(times.map((t) => t.classId), [5]);
  });

  test('a 403 on the classes means no classes', () async {
    classesFailure = const ApiException('no', 403);
    final fresh = await repository().refresh();
    expect(fresh.classes, isEmpty);
    expect(fresh.events, hasLength(8));
  });

  test('any other failure keeps the saved copy as it was', () async {
    final saved = now;
    await repository().refresh();
    now = now.add(const Duration(hours: 2));
    answer = _answer([('moved', '2027-01-12')]);
    for (final status in [0, 401, 408, 500]) {
      classesFailure = ApiException('failed', status);
      await expectLater(repository().refresh(), throwsA(isA<ApiException>()));
    }
    classesFailure = null;
    calendarFailure = const ApiException('no', 403);
    await expectLater(repository().refresh(), throwsA(isA<ApiException>()));
    expect(repository().read()!.fetchedAt, saved);
    expect(repository().read()!.events, hasLength(8));
  });

  test('a malformed answer never replaces a good copy', () async {
    await repository().refresh();
    answer = {'calendars': <Object?>[]};
    await expectLater(repository().refresh(), throwsA(isA<TypeError>()));
    expect(repository().read()!.events, hasLength(8));
  });

  test('an unreadable copy counts as none', () async {
    await box.put('event_calendar:7', {
      'savedAt': now.toIso8601String(),
      'owner': 7,
      'data': '{not json',
    });
    expect(repository().read(), isNull);
  });

  test('TC-CAL-R7-01 a moved, an added and a withdrawn event replace the '
      'last list', () async {
    answer = _answer([('moved', '2027-01-12'), ('withdrawn', '2027-01-14')]);
    await repository().refresh();

    answer = _answer([('moved', '2027-01-13'), ('added', '2027-01-20')]);
    await repository().refresh();

    final after = repository().read()!;
    expect(after.events.map((e) => e.id), ['moved', 'added']);
    expect(after.events.first.dates.single.date, DateTime.utc(2027, 1, 13));
  });

  Future<void> answerArrivesAfter(Future<void> Function() signOut) async {
    final pending = Completer<Map<String, Object?>>();
    final refresh = repository(fetch: () => pending.future).refresh();
    final refused = expectLater(refresh, throwsStateError);
    await signOut();
    pending.complete(answer);
    await refused;
    expect(box.keys, isEmpty);
  }

  test('TC-CAL-R10-01 an answer after sign-out is not saved', () async {
    await answerArrivesAfter(() async => signedIn = false);
  });

  // Sign-out wipes the device before it forgets who was signed in.
  test('TC-CAL-R10-02 nor one that arrives just after the wipe', () async {
    await answerArrivesAfter(EventCalendarRepository.clearAll);
  });
}
