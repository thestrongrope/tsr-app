import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/providers/class_scheduled_notifications_provider.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/meetings/providers/meetings_provider.dart';

import 'fake_meetings_repository.dart';

final now = DateTime(2027, 6, 15, 12);

Future<void> pumpMeetings(
  WidgetTester tester,
  Widget screen,
  FakeMeetingsRepository repository, {
  Size size = const Size(360, 2400),
  double textScale = 1,
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        meetingsRepositoryProvider.overrideWithValue(repository),
        recentActionsMemberProvider.overrideWithValue(1),
        eventCalendarClockProvider.overrideWithValue(() => now),
        deviceTimezoneProvider.overrideWith((_) async => 'Europe/London'),
      ],
      child: MaterialApp(
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(
            context,
          ).copyWith(textScaler: TextScaler.linear(textScale)),
          child: child!,
        ),
        home: screen,
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Finder key(String value) => find.byKey(ValueKey(value));

Future<void> tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}
