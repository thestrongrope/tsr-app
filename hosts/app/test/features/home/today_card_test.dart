import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/event_calendar/calendar_choices_store.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_screen.dart';
import 'package:the_strong_rope/features/home/presentation/widgets/today_card.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/meetings/models/meeting.dart';
import 'package:the_strong_rope/features/meetings/providers/meetings_provider.dart';
import 'package:the_strong_rope/features/meetings/screens/meeting_screen.dart';
import 'package:timezone/data/latest.dart' as tz_data;

import '../event_calendar/sample.dart';
import '../event_calendar/screen_harness.dart';
import '../meetings/fake_meetings_repository.dart';

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

class _Auth extends StateNotifier<AuthState> implements AuthNotifier {
  _Auth() : super(const AuthState(status: AuthStatus.authenticated));

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// The sample's calendar fetched on [day], or today.
EventCalendar _fetched({
  Map<String, Object?>? answer,
  DateTime? day,
  List<ShownClass> classes = const [exampleClass],
}) => EventCalendar.fromAnswer(
  answer ?? sampleAnswer(),
  fetchedAt: day ?? today,
  classes: classes,
);

late DateTime _now;

Future<void> _pump(
  WidgetTester tester, {
  FakeRepository? repository,
  FakeChoices? choices,
  Size window = const Size(400, 2400),
  double textScale = 1,
}) async {
  tz_data.initializeTimeZones();
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        authStateProvider.overrideWith((ref) => _Auth()),
        recentActionsMemberProvider.overrideWithValue(1),
        meetingsRepositoryProvider.overrideWithValue(
          FakeMeetingsRepository([meetingJson()]),
        ),
        isOfflineProvider.overrideWith(_Online.new),
        eventCalendarClockProvider.overrideWithValue(() => _now),
        eventCalendarRepositoryFactoryProvider.overrideWithValue(
          (_) => repository ?? FakeRepository(_fetched()),
        ),
        calendarChoicesStoreFactoryProvider.overrideWithValue(
          (_) => choices ?? FakeChoices(),
        ),
      ],
      child: MaterialApp.router(
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(
            context,
          ).copyWith(textScaler: TextScaler.linear(textScale)),
          child: child!,
        ),
        routerConfig: GoRouter(
          routes: [
            GoRoute(
              path: '/',
              builder: (_, _) => const Scaffold(
                body: SingleChildScrollView(child: TodayCard()),
              ),
            ),
            GoRoute(
              path: '/calendar',
              builder: (_, _) => const EventCalendarScreen(),
            ),
          ],
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  setUp(() => _now = today);

  testWidgets('TC-CAL-R56-01 both dates and everything of today, marked', (
    tester,
  ) async {
    final answer = answerWith([
      occasion('feast', '2027-06-15', mark: 'celebration'),
      {
        'id': 'quiz-today',
        'title': 'Example quiz today',
        'kind': 'quiz',
        'hijri': null,
        'dates': [
          {'calendar': 'tsr', 'date': '2027-06-15'},
        ],
      },
    ]);
    await _pump(tester, repository: FakeRepository(_fetched(answer: answer)));

    expect(find.text('Tuesday 15 June 2027'), findsOneWidget);
    expect(
      find.text('10 Muharram 1449 (Example calendar one)'),
      findsOneWidget,
    );
    expect(find.text('Example occasion C'), findsOneWidget);
    expect(find.text('Occasion, mourning'), findsOneWidget);
    expect(markIcon(Icons.flag, AppTheme.mourningBlack), findsOneWidget);
    expect(find.text('Example feast'), findsOneWidget);
    expect(find.text('Occasion, celebration'), findsOneWidget);
    expect(markIcon(Icons.star, AppTheme.celebrationGreen), findsOneWidget);
    expect(find.text('Example quiz today'), findsOneWidget);
    expect(markIcon(Icons.quiz_outlined, AppTheme.mediumText), findsOneWidget);
    expect(find.textContaining(RegExp(r'^EX1, \d+:\d\d')), findsOneWidget);
    expect(
      markIcon(Icons.school_outlined, AppTheme.mediumText),
      findsOneWidget,
    );
    expect(find.text('Nothing today'), findsNothing);
    expect(find.textContaining('Next:'), findsNothing);
    expect(find.textContaining('Last updated'), findsNothing);
  });

  testWidgets('TC-R70-01 today\'s meeting has its icon and word, is struck '
      'when cancelled, and a tap opens it', (tester) async {
    final calendar = EventCalendar.fromAnswer(
      sampleAnswer(),
      fetchedAt: today,
      classes: const [],
      meetings: [
        MeetingSummary.fromJson(meetingJson(startsAt: '2027-06-15T11:00:00Z')),
        MeetingSummary.fromJson(
          meetingJson(
            id: 2,
            name: 'Delta Circle',
            group: true,
            status: 'cancelled',
            startsAt: '2027-06-15T11:30:00Z',
          ),
        ),
      ],
    );
    await _pump(tester, repository: FakeRepository(calendar));

    expect(find.text('Meeting'), findsOneWidget);
    expect(find.text('Meeting, cancelled'), findsOneWidget);
    expect(
      markIcon(Icons.groups_outlined, AppTheme.mediumText),
      findsNWidgets(2),
    );
    expect(find.textContaining('Alpha Desk, '), findsOneWidget);
    expect(find.text('Nothing today'), findsNothing);
    await tester.tap(find.textContaining('Alpha Desk, '));
    await tester.pumpAndSettle();
    expect(find.byType(MeetingScreen), findsOneWidget);
  });

  testWidgets('TC-CAL-R56-02 the calendars followed and the month moved are '
      'those of the calendar', (tester) async {
    _now = DateTime(2027, 6, 16, 12);
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['example-one'],
        main: 'example-one',
        shifts: [MonthShift('example-one', 1449, 1, 1)],
      );
    await _pump(tester, choices: choices);

    expect(find.textContaining('10 Muharram 1449'), findsWidgets);
    expect(find.text('Example occasion C'), findsOneWidget);
    expect(find.text('Printed 15 Jun, moved by you'), findsOneWidget);
  });

  testWidgets('TC-CAL-R56-02 an occasion two followed calendars date apart '
      'names whose date it is, and says they differ', (tester) async {
    _now = DateTime(2027, 6, 16, 12);
    final choices = FakeChoices()
      ..saved = const CalendarChoices(
        followed: ['example-one', 'example-two'],
        main: 'example-one',
        shifts: [],
      );
    await _pump(tester, choices: choices);

    expect(
      find.text('11 Muharram 1449 (Example calendar one)'),
      findsOneWidget,
    );
    expect(find.text('Example occasion C'), findsOneWidget);
    expect(find.text('Example calendar two'), findsOneWidget);
    expect(find.text('10 Muharram 1449'), findsOneWidget);
    expect(find.text('Calendars can differ by a day'), findsOneWidget);
  });

  testWidgets('TC-CAL-R57-01 a tap opens the calendar on today, also after '
      'another day was chosen', (tester) async {
    await _pump(tester);
    for (var visit = 0; visit < 2; visit++) {
      await tester.tap(find.text('Tuesday 15 June 2027'));
      await tester.pumpAndSettle();
      expect(
        inside('event_calendar_day_panel', 'Tuesday 15 June 2027'),
        findsOneWidget,
      );
      await tapKey(tester, 'event_calendar_day_2027-06-20');
      await tester.pageBack();
      await tester.pumpAndSettle();
    }
  });

  testWidgets('TC-CAL-R58-01 a day with nothing names the next occasion', (
    tester,
  ) async {
    _now = DateTime(2027, 6, 16, 12);
    final answer = answerWith([
      occasion('coming', '2027-06-24', mark: 'mourning'),
    ]);
    await _pump(tester, repository: FakeRepository(_fetched(answer: answer)));
    expect(find.text('Nothing today'), findsOneWidget);
    expect(find.text('Next: 24 Jun 2027'), findsOneWidget);
    expect(find.text('Example coming'), findsOneWidget);
    expect(find.text('Occasion, mourning'), findsOneWidget);
    expect(markIcon(Icons.flag, AppTheme.mourningBlack), findsOneWidget);
    expect(find.textContaining('quiz'), findsNothing);
  });

  testWidgets('TC-CAL-R58-01 with no occasion ahead it says only that', (
    tester,
  ) async {
    _now = DateTime(2029, 6, 13, 12);
    await _pump(tester);
    expect(find.text('Nothing today'), findsOneWidget);
    expect(find.textContaining('Next:'), findsNothing);
  });

  testWidgets('TC-CAL-R59-01 each midnight and a resume bring the new day', (
    tester,
  ) async {
    await _pump(tester);
    for (final (day, heading) in [
      (16, 'Wednesday 16 June 2027'),
      (17, 'Thursday 17 June 2027'),
    ]) {
      _now = DateTime(2027, 6, day, 0, 0, 1);
      await tester.pump(const Duration(days: 1, seconds: 1));
      expect(find.text(heading), findsOneWidget);
    }

    _now = DateTime(2027, 6, 19, 9);
    for (final state in [
      AppLifecycleState.inactive,
      AppLifecycleState.hidden,
      AppLifecycleState.paused,
      AppLifecycleState.hidden,
      AppLifecycleState.inactive,
      AppLifecycleState.resumed,
    ]) {
      tester.binding.handleAppLifecycleStateChanged(state);
    }
    await tester.pump();
    expect(find.text('Saturday 19 June 2027'), findsOneWidget);

    // A timer left behind fails the test.
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('TC-CAL-R60-01 a failed read shows the saved copy and its date', (
    tester,
  ) async {
    final repository = _SavedOnly(_fetched(day: DateTime.utc(2027, 6, 13, 12)));
    await _pump(tester, repository: repository);
    expect(find.text('Example occasion C'), findsOneWidget);
    expect(find.text('Last updated 13 Jun 2027'), findsOneWidget);
  });

  testWidgets('TC-CAL-R60-02 with nothing saved it still opens the calendar', (
    tester,
  ) async {
    await _pump(
      tester,
      repository: FakeRepository(null)..failure = StateError('offline'),
    );
    expect(find.text('Tuesday 15 June 2027'), findsOneWidget);
    expect(find.text('Nothing today'), findsNothing);
    await tester.tap(find.text('Open the calendar'));
    await tester.pumpAndSettle();
    expect(find.byType(EventCalendarScreen), findsOneWidget);
  });

  testWidgets(
    'TC-CAL-R60-03 with no calendar published only the classes show',
    (tester) async {
      await _pump(
        tester,
        repository: FakeRepository(
          _fetched(answer: {'calendars': <Object?>[], 'events': <Object?>[]}),
        ),
      );
      expect(find.textContaining('EX1'), findsOneWidget);
      expect(find.text('Open the calendar'), findsOneWidget);
      expect(find.text('Nothing today'), findsNothing);
    },
  );

  testWidgets('the card holds at text size 2.0 on a narrow phone', (
    tester,
  ) async {
    await _pump(tester, window: const Size(320, 640), textScale: 2);
    expect(tester.takeException(), isNull);
  });
}

/// Offline with a saved copy.
class _SavedOnly extends FakeRepository {
  _SavedOnly(super.calendar);

  @override
  Future<EventCalendar> refresh() async => throw StateError('offline');
}
