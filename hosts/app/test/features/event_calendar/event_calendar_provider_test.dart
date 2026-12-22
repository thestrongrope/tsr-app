import 'dart:async';
import 'dart:io';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_repository.dart';
import 'package:the_strong_rope/features/event_calendar/shown_events.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';

import 'sample.dart';

EventCalendar _calendar(int day) => EventCalendar(
  fetchedAt: DateTime.utc(2027, 1, day),
  calendars: const [],
  events: const [],
  classes: const [],
);

class _Offline extends OfflineNotifier {
  @override
  bool build() => false;
  void change(bool offline) => state = offline;
}

class _Member extends Notifier<int> {
  @override
  int build() => 7;

  void become(int token) => state = token;
}

/// Answers a calendar of its own member's, told apart by the day.
class _OfMember implements EventCalendarRepository {
  _OfMember(this.owner);

  @override
  final int owner;

  @override
  EventCalendar? read() => null;

  @override
  Future<EventCalendar> refresh() async => _calendar(owner);
}

class _Repository implements EventCalendarRepository {
  EventCalendar? saved;
  Object? failure;
  Completer<void>? hold;
  int fetched = 0;

  @override
  int get owner => 1;

  @override
  EventCalendar? read() => saved;

  @override
  Future<EventCalendar> refresh() async {
    final number = ++fetched;
    await hold?.future;
    if (failure case final error?) throw error;
    return saved = _calendar(number);
  }
}

void main() {
  late DateTime now;
  late _Repository repository;
  late _Offline offline;
  late ProviderContainer container;

  setUp(() {
    now = DateTime.utc(2027, 3, 12);
    repository = _Repository();
    offline = _Offline();
  });

  Future<void> open({int? member = 1}) async {
    container = ProviderContainer(
      overrides: [
        recentActionsMemberProvider.overrideWithValue(member),
        isOfflineProvider.overrideWith(() => offline),
        eventCalendarClockProvider.overrideWithValue(() => now),
        eventCalendarRepositoryFactoryProvider.overrideWithValue(
          (_) => repository,
        ),
      ],
    );
    addTearDown(container.dispose);
    container.listen(eventCalendarProvider, (_, _) {});
    await pumpEventQueue();
  }

  EventCalendar? shown() => container.read(eventCalendarProvider).value;

  Future<void> resume() async {
    PermissionsNotifier.resumeEvents.add(null);
    await pumpEventQueue();
  }

  test('TC-CAL-R7-02 fetches on open and on resume after 1 hour', () async {
    await open();
    expect(repository.fetched, 1);
    now = now.add(const Duration(minutes: 59));
    await resume();
    expect(repository.fetched, 1);
    now = now.add(const Duration(minutes: 1));
    await resume();
    expect(repository.fetched, 2);
  });

  test('fetches again each time the calendar is opened', () async {
    await open();
    final subscription = container.listen(eventCalendarProvider, (_, _) {});
    subscription.close();
    container.dispose();
    await open();
    expect(repository.fetched, 2);
  });

  test('fetches when the phone is back online, and on pull-down', () async {
    await open();
    offline.change(true);
    await pumpEventQueue();
    expect(repository.fetched, 1);
    offline.change(false);
    await pumpEventQueue();
    expect(repository.fetched, 2);
    await container.read(eventCalendarProvider.notifier).refresh();
    expect(repository.fetched, 3);
  });

  test('back online during a fetch fetches once more after it', () async {
    repository.hold = Completer();
    await open();
    offline.change(true);
    offline.change(false);
    await pumpEventQueue();
    expect(repository.fetched, 1);
    repository.hold!.complete();
    repository.hold = null;
    await pumpEventQueue();
    expect(repository.fetched, 2);
  });

  test('TC-CAL-R9-03 the saved copy shows while fetching and after it '
      'fails', () async {
    repository
      ..saved = _calendar(9)
      ..hold = Completer();
    await open();
    expect(shown()!.fetchedAt, DateTime.utc(2027, 1, 9));
    repository
      ..failure = StateError('offline')
      ..hold!.complete();
    await pumpEventQueue();
    expect(shown()!.fetchedAt, DateTime.utc(2027, 1, 9));
  });

  test(
    'with nothing saved a failure is an error, and resume retries',
    () async {
      repository.failure = StateError('offline');
      await open();
      expect(container.read(eventCalendarProvider).hasError, isTrue);
      repository.failure = null;
      await resume();
      expect(shown(), isNotNull);
    },
  );

  test('TC-CAL-R38-04 choices apply offline to the saved copy, and a change '
      'fetches nothing', () async {
    final dir = await Directory.systemTemp.createTemp('calendar_offline_test');
    Hive.init(dir.path);
    addTearDown(() async {
      await Hive.close();
      await dir.delete(recursive: true);
    });
    await Hive.openBox<dynamic>(AppConstants.settingsBoxKey);
    const shift = MonthShift('example-one', 1449, 1, 1);
    await CalendarChoicesStore(
      1,
    ).save(withShift(sampleCalendar().calendars, null, shift));
    repository
      ..saved = sampleCalendar()
      ..failure = StateError('offline');
    await open();
    container.listen(calendarChoicesProvider, (_, _) {});

    List<DateTime> occasion() => [
      for (final s in shownEvents(
        shown()!.events,
        shown()!.calendars,
        resolveChoices(
          shown()!.calendars,
          container.read(calendarChoicesProvider),
        ),
      ))
        if (s.event.id == 'example-occasion-c') s.date,
    ];

    expect(occasion(), [DateTime.utc(2027, 6, 16)]);
    await container
        .read(calendarChoicesProvider.notifier)
        .shiftMonth(
          shown()!.calendars,
          const MonthShift('example-one', 1449, 1, 0),
        );
    expect(occasion(), [DateTime.utc(2027, 6, 15)]);
    expect(repository.fetched, 1);
  });

  test('a member switch while the calendar is open shows the new member\'s '
      'calendar', () async {
    final member = NotifierProvider<_Member, int>(_Member.new);
    container = ProviderContainer(
      overrides: [
        recentActionsMemberProvider.overrideWith((ref) => ref.watch(member)),
        isOfflineProvider.overrideWith(() => offline),
        eventCalendarRepositoryFactoryProvider.overrideWithValue(_OfMember.new),
      ],
    );
    addTearDown(container.dispose);
    container.listen(eventCalendarProvider, (_, _) {});
    await pumpEventQueue();

    for (final token in [7, 8, 7]) {
      container.read(member.notifier).become(token);
      await pumpEventQueue();
      expect(shown()!.fetchedAt, DateTime.utc(2027, 1, token));
    }
  });

  test('a guest has no calendar and nothing is fetched', () async {
    await open(member: null);
    expect(container.read(eventCalendarProvider).hasValue, isTrue);
    expect(shown(), isNull);
    expect(repository.fetched, 0);
  });
}
