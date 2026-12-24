import 'dart:io';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';

import 'sample.dart';

const _choices = CalendarChoices(
  followed: ['tsr', 'example-one'],
  main: 'example-one',
  shifts: [MonthShift('example-one', 1449, 1, 1)],
);

class _Member extends Notifier<int> {
  @override
  int build() => 7;

  void become(int token) => state = token;
}

void main() {
  late Directory dir;

  Future<Box<dynamic>> openBox() =>
      Hive.openBox<dynamic>(AppConstants.settingsBoxKey);

  setUp(() async {
    dir = await Directory.systemTemp.createTemp('calendar_choices_test');
    Hive.init(dir.path);
    await openBox();
  });

  tearDown(() async {
    await Hive.close();
    await dir.delete(recursive: true);
  });

  test('TC-CAL-R38-01 choices survive a restart', () async {
    await CalendarChoicesStore(7).save(_choices);
    await Hive.close();
    final box = await openBox();

    expect(box.keys, ['calendar_choices:7']);
    final read = CalendarChoicesStore(7).read()!;
    expect(read.followed, _choices.followed);
    expect(read.main, 'example-one');
    expect(read.shifts, _choices.shifts);
  });

  test('TC-CAL-R38-02 another member reads none', () async {
    await CalendarChoicesStore(7).save(_choices);
    expect(CalendarChoicesStore(8).read(), isNull);
  });

  test('a document that cannot be read counts as no choices', () async {
    final box = Hive.box<dynamic>(AppConstants.settingsBoxKey);
    for (final stored in [
      '{not json',
      '{"followed":1}',
      '{"followed":[],"main":null,"shifts":[{"calendar":"a","year":1,'
          '"month":1,"days":5}]}',
      7,
    ]) {
      await box.put('calendar_choices:7', stored);
      expect(CalendarChoicesStore(7).read(), isNull, reason: '$stored');
    }
  });

  test('delete removes that member\'s key only', () async {
    await CalendarChoicesStore(7).save(_choices);
    await CalendarChoicesStore(8).save(_choices);
    await CalendarChoicesStore(7).delete();
    expect(Hive.box<dynamic>(AppConstants.settingsBoxKey).keys, [
      'calendar_choices:8',
    ]);
  });

  group('provider', () {
    final calendars = sampleCalendar().calendars;

    ProviderContainer open(int? member) {
      final container = ProviderContainer(
        overrides: [recentActionsMemberProvider.overrideWithValue(member)],
      );
      addTearDown(container.dispose);
      container.listen(calendarChoicesProvider, (_, _) {});
      return container;
    }

    test('TC-CAL-R38-03 a change applies at once and is saved', () async {
      final container = open(7);
      final notifier = container.read(calendarChoicesProvider.notifier);
      // Two quick changes: the second must not lose the first.
      final first = notifier.follow(calendars, 'example-two', on: true);
      final second = notifier.shiftMonth(
        calendars,
        const MonthShift('example-one', 1449, 1, 1),
      );
      expect(container.read(calendarChoicesProvider)!.shifts, hasLength(1));
      await Future.wait([first, second]);
      await notifier.makeMain(calendars, 'example-two');

      final saved = CalendarChoicesStore(7).read()!;
      expect(saved.followed, ['tsr', 'example-one', 'example-two']);
      expect(saved.main, 'example-two');
      expect(saved.shifts, hasLength(1));
    });

    test('a failed save restores the choices and is reported', () async {
      final container = open(7);
      final notifier = container.read(calendarChoicesProvider.notifier);
      await Hive.box<dynamic>(AppConstants.settingsBoxKey).close();

      await expectLater(
        notifier.follow(calendars, 'example-two', on: true),
        throwsA(isA<HiveError>()),
      );
      expect(container.read(calendarChoicesProvider), isNull);
    });

    test('a member switch while the app runs shows the new member\'s '
        'choices', () async {
      await CalendarChoicesStore(7).save(_choices);
      final member = NotifierProvider<_Member, int>(_Member.new);
      final container = ProviderContainer(
        overrides: [
          recentActionsMemberProvider.overrideWith((ref) => ref.watch(member)),
        ],
      );
      addTearDown(container.dispose);
      container.listen(calendarChoicesProvider, (_, _) {});
      List<MonthShift>? shifts() =>
          container.read(calendarChoicesProvider)?.shifts;

      expect(shifts(), _choices.shifts);
      container.read(member.notifier).become(8);
      await pumpEventQueue();
      expect(shifts(), isNull);
      container.read(member.notifier).become(7);
      await pumpEventQueue();
      expect(shifts(), _choices.shifts);
    });

    test('a guest has no choices and saves none', () async {
      final container = open(null);
      await container
          .read(calendarChoicesProvider.notifier)
          .follow(calendars, 'example-two', on: true);
      expect(container.read(calendarChoicesProvider), isNull);
      expect(Hive.box<dynamic>(AppConstants.settingsBoxKey).keys, isEmpty);
    });
  });
}
