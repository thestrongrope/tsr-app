import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_repository.dart';
import 'package:the_strong_rope/features/meetings/models/meeting.dart';
import 'package:the_strong_rope/features/meetings/screens/meeting_screen.dart';

import '../meetings/fake_meetings_repository.dart';
import 'sample.dart';
import 'screen_harness.dart';

EventCalendar _withMeetings(List<Map<String, dynamic>> meetings) =>
    EventCalendar.fromAnswer(
      sampleAnswer(),
      fetchedAt: DateTime.utc(2027, 6, 14, 10),
      classes: const [],
      meetings: [for (final m in meetings) MeetingSummary.fromJson(m)],
    );

// Midday UTC: the same day in every zone a test runs in.
Map<String, dynamic> _live({String status = 'planned'}) => meetingJson(
  id: 8,
  startsAt: '2027-06-15T11:00:00Z',
  length: 30,
  status: status,
);

Future<void> _pump(WidgetTester tester, Map<String, dynamic> meeting) =>
    pumpCalendar(
      tester,
      repository: FakeRepository(_withMeetings([meeting])),
      meetings: FakeMeetingsRepository([meeting]),
    );

Finder _struck(String text) => find.byWidgetPredicate(
  (w) =>
      w is Text &&
      w.data == text &&
      w.style?.decoration == TextDecoration.lineThrough,
);

void main() {
  testWidgets('TC-R70-01 a meeting shows in month, week, day and agenda, with '
      'its icon and word, in neither green nor black', (tester) async {
    await _pump(tester, _live());
    final icon = markIcon(Icons.groups_outlined, AppTheme.mediumText);
    for (final view in ['month', 'week', 'day', 'agenda']) {
      await tapKey(tester, 'event_calendar_view_$view');
      expect(icon, findsWidgets, reason: view);
      expect(find.textContaining('Meeting'), findsWidgets, reason: view);
      expect(find.textContaining('Alpha Desk'), findsWidgets, reason: view);
    }
  });

  testWidgets('TC-R71-01 a tap on a meeting opens its page', (tester) async {
    await _pump(tester, _live());
    for (final view in ['month', 'day']) {
      await tapKey(tester, 'event_calendar_view_$view');
      await tapKey(tester, 'event_calendar_meeting_8');
      expect(find.byType(MeetingScreen), findsOneWidget, reason: view);
      await tester.pageBack();
      await tester.pumpAndSettle();
    }
  });

  testWidgets('TC-R75-01 a cancelled meeting is struck through and said as '
      'cancelled', (tester) async {
    final semantics = tester.ensureSemantics();
    await _pump(tester, _live(status: 'cancelled'));
    expect(_struck('Alpha Desk'), findsOneWidget);
    expect(find.text('Meeting, cancelled'), findsOneWidget);
    await tapKey(tester, 'event_calendar_view_day');
    expect(
      find.bySemanticsLabel(RegExp('Meeting, cancelled: Alpha Desk')),
      findsOneWidget,
    );
    semantics.dispose();
  });

  testWidgets('a month the saved calendar does not cover is asked for', (
    tester,
  ) async {
    final later = meetingJson(id: 9, startsAt: '2027-09-15T11:00:00Z');
    final meetings = FakeMeetingsRepository([later]);
    await pumpCalendar(
      tester,
      repository: FakeRepository(_withMeetings([])),
      meetings: meetings,
    );
    expect(meetings.asked, isEmpty);
    for (var i = 0; i < 3; i++) {
      await tapKey(tester, 'event_calendar_next_month');
    }
    await tapKey(tester, 'event_calendar_view_agenda');
    expect(find.text('Alpha Desk'), findsOneWidget);
    for (final (from, to) in meetings.asked) {
      expect(to.difference(from).inDays, lessThanOrEqualTo(99));
    }
  });

  group('TC-R76-01 the saved calendar', () {
    late Box<dynamic> box;
    Object? failure;

    setUp(() async {
      box = await Hive.openBox(AppConstants.cacheBoxKey, bytes: Uint8List(0));
      failure = null;
    });
    tearDown(Hive.close);

    EventCalendarRepository repository() => EventCalendarRepository(
      owner: 7,
      box: box,
      fetch: () async => sampleAnswer(),
      fetchClasses: () async => const [],
      fetchMeetings: (from, to) async {
        expect(to.difference(from).inDays, lessThanOrEqualTo(99));
        if (failure case final error?) throw error;
        return [meetingJson(id: 8), meetingJson(id: 9, invited: false)];
      },
      clock: () => DateTime.utc(2027, 6, 15),
      isCurrentOwner: () => true,
    );

    test(
      'keeps the meetings the member is invited to, until sign-out',
      () async {
        await repository().refresh();
        expect(repository().read()!.meetings.map((m) => m.id), [8]);

        await EventCalendarRepository.clearAll();
        expect(repository().read(), isNull);
        expect(box.values.join(), isNot(contains('Alpha Desk')));
      },
    );

    test('keeps the last meetings when only that call fails', () async {
      await repository().refresh();
      failure = const ApiException('Broken', 500);
      final calendar = await repository().refresh();
      expect(calendar.meetings.map((m) => m.id), [8]);
      expect(calendar.events, isNotEmpty);
    });

    test('has none from an older server', () async {
      failure = const ApiException('Not Found', 404);
      final calendar = await repository().refresh();
      expect(calendar.meetings, isEmpty);
    });
  });
}
