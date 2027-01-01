import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/classes/models/class_schedule.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_repository.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_screen.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/meetings/providers/meetings_provider.dart';
import 'package:timezone/data/latest.dart' as tz_data;

import '../meetings/fake_meetings_repository.dart';
import 'sample.dart';

/// Tuesday.
final today = DateTime(2027, 6, 15, 12);

/// 15:30 in India is the same day from Los Angeles to Auckland.
const exampleClass = ShownClass(
  id: 7,
  code: 'EX1',
  schedules: [
    ClassSchedule(day: 2, hour: 15, minute: 30, timezone: 'Asia/Kolkata'),
  ],
);

EventCalendar screenCalendar({
  List<ShownClass> classes = const [exampleClass],
  Map<String, Object?>? answer,
}) => EventCalendar.fromAnswer(
  answer ?? sampleAnswer(),
  fetchedAt: DateTime.utc(2027, 6, 14, 10),
  classes: classes,
);

class FakeChoices implements CalendarChoicesStore {
  CalendarChoices? saved;
  bool failSaves = false;

  @override
  int get owner => 1;

  @override
  CalendarChoices? read() => saved;

  @override
  Future<void> save(CalendarChoices choices) async {
    if (failSaves) throw StateError('disk full');
    saved = choices;
  }

  @override
  Future<void> delete() async => saved = null;
}

class FakeRepository implements EventCalendarRepository {
  FakeRepository(this.calendar);

  EventCalendar? calendar;
  Object? failure;
  int fetched = 0;
  Completer<void>? hold;

  @override
  int get owner => 1;

  @override
  EventCalendar? read() => failure == null ? calendar : null;

  @override
  Future<EventCalendar> refresh() async {
    fetched++;
    await hold?.future;
    if (failure case final error?) throw error;
    return calendar!;
  }
}

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

class _Auth extends StateNotifier<AuthState> implements AuthNotifier {
  _Auth(AuthStatus status) : super(AuthState(status: status));

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Future<void> pumpCalendar(
  WidgetTester tester, {
  FakeChoices? choices,
  FakeRepository? repository,
  FakeMeetingsRepository? meetings,
  Size window = const Size(400, 2400),
  double textScale = 1,
  bool signedIn = true,
  double systemBar = 0,
}) async {
  tz_data.initializeTimeZones();
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  // As in the app: the calendar over the tabs, a class page inside them.
  final router = GoRouter(
    initialLocation: '/calendar',
    routes: [
      GoRoute(
        path: '/calendar',
        builder: (_, _) => const EventCalendarScreen(),
      ),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => shell,
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: '/classes',
                builder: (_, _) => const Text('classes'),
                routes: [
                  GoRoute(
                    path: ':id/dashboard',
                    builder: (_, state) =>
                        Text('class page ${state.pathParameters['id']}'),
                  ),
                ],
              ),
            ],
          ),
        ],
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        authStateProvider.overrideWith(
          (ref) => _Auth(
            signedIn ? AuthStatus.authenticated : AuthStatus.unauthenticated,
          ),
        ),
        recentActionsMemberProvider.overrideWithValue(signedIn ? 1 : null),
        meetingsRepositoryProvider.overrideWithValue(
          meetings ?? FakeMeetingsRepository(),
        ),
        isOfflineProvider.overrideWith(_Online.new),
        eventCalendarClockProvider.overrideWithValue(() => today),
        eventCalendarRepositoryFactoryProvider.overrideWithValue(
          (_) => repository ?? FakeRepository(screenCalendar()),
        ),
        calendarChoicesStoreFactoryProvider.overrideWithValue(
          (_) => choices ?? FakeChoices(),
        ),
      ],
      child: MaterialApp.router(
        routerConfig: router,
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(context).copyWith(
            textScaler: TextScaler.linear(textScale),
            padding: EdgeInsets.only(bottom: systemBar),
          ),
          child: child!,
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> tapKey(WidgetTester tester, String key) async {
  final finder = find.byKey(ValueKey(key));
  // Only when it is off screen: on a grid cell this would also turn the
  // month's page.
  if (finder.hitTestable().evaluate().isEmpty) {
    await tester.ensureVisible(finder);
    await tester.pumpAndSettle();
  }
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

/// The icon that stands for an entry's kind or mark, with its colour.
Finder markIcon(IconData icon, Color color) => find.byWidgetPredicate(
  (widget) => widget is Icon && widget.icon == icon && widget.color == color,
);

/// The sample with more events.
Map<String, Object?> answerWith(List<Map<String, Object?>> events) {
  final answer = sampleAnswer();
  (answer['events']! as List).addAll(events);
  return answer;
}

/// An occasion of the default calendar in the sample.
Map<String, Object?> occasion(String id, String date, {Object? mark}) => {
  'id': id,
  'title': 'Example $id',
  'kind': 'occasion',
  'mark': ?mark,
  'hijri': {'year': 1449, 'month': 1, 'day': 10},
  'dates': [
    {'calendar': 'example-one', 'date': date},
  ],
};

Finder byKey(String key) => find.byKey(ValueKey(key));

Finder inside(String key, String text) =>
    find.descendant(of: byKey(key), matching: find.textContaining(text));

/// Scrolls the list keyed [list] to its end and says where its content stops.
Future<double> endOf(WidgetTester tester, String list) async {
  final scrollable = tester.state<ScrollableState>(
    find.descendant(of: byKey(list), matching: find.byType(Scrollable)).first,
  );
  scrollable.position.jumpTo(scrollable.position.maxScrollExtent);
  await tester.pumpAndSettle();
  return tester
      .getBottomLeft(
        find.descendant(of: byKey(list), matching: find.byType(Column)).first,
      )
      .dy;
}
