import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:riverpod/legacy.dart';
import 'package:timezone/data/latest.dart' as tz_data;
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/theme/app_theme.dart';
import 'package:the_strong_rope/core/version/store_links.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_models.dart';
import 'package:the_strong_rope/features/event_calendar/event_calendar_provider.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/providers/grand_quiz_provider.dart';
import 'package:the_strong_rope/features/home/models/recent_action.dart';
import 'package:the_strong_rope/features/home/models/pending_class_forms.dart';
import 'package:the_strong_rope/features/home/models/pending_mcq.dart';
import 'package:the_strong_rope/features/home/presentation/home_screen.dart';
import 'package:the_strong_rope/features/home/providers/pending_forms_provider.dart';
import 'package:the_strong_rope/features/home/repositories/pending_forms_repository.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/home/services/recent_actions_store.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';
import 'package:the_strong_rope/features/reports/models/this_week.dart';
import 'package:the_strong_rope/features/reports/providers/reports_provider.dart';
import 'package:the_strong_rope/features/video_guides/providers/video_guides_provider.dart';
import 'package:the_strong_rope/features/wordpress/models/tsr_article.dart';
import 'package:the_strong_rope/features/wordpress/providers/tsr_providers.dart';
import 'package:the_strong_rope/features/wordpress/services/tsr_web_service.dart';

import '../../support/content_width.dart';
import '../../support/video_guides.dart';
import '../event_calendar/screen_harness.dart'
    show FakeChoices, FakeRepository, exampleClass;

class _FixedAuth extends StateNotifier<AuthState> implements AuthNotifier {
  _FixedAuth([AuthState? state])
    : super(
        state ??
            const AuthState(
              status: AuthStatus.authenticated,
              user: User(
                id: 1,
                token: 7,
                email: 'a@example.com',
                name: 'Test Member',
                roleId: 1,
              ),
            ),
      );

  @override
  Future<void> refreshUser() async {}

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FixedPermissions extends PermissionsNotifier {
  _FixedPermissions(
    List<String> permissions,
    PermissionScopes scopes, {
    this.refreshFails = false,
  }) {
    state = PermissionsState(
      payload: PermissionsPayload(
        version: 4,
        permissions: permissions,
        scopes: scopes,
        issuedAt: '',
      ),
    );
  }

  final bool refreshFails;

  @override
  Future<void> fetchAndSave() async {
    if (refreshFails) {
      state = state.copyWith(stale: true, error: 'offline');
    }
  }
}

class _FixedClasses extends StateNotifier<ClassesState>
    implements ClassesNotifier {
  _FixedClasses(super.state);

  var refreshed = 0;

  @override
  Future<void> loadClasses({bool allowSaved = true}) async {}

  @override
  Future<void> refresh() async => refreshed++;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// Stands in for GET /me/pending-forms: the list it answers, or an error, and how often it was asked.
class _FakePendingForms implements PendingFormsRepository {
  _FakePendingForms(this.items, {this.mcqs = const [], this.fails = false});

  final List<PendingClassForms> items;
  final List<PendingMcq> mcqs;
  final bool fails;
  var calls = 0;

  @override
  Future<PendingReminders> getPending() async {
    calls++;
    if (fails) throw Exception('offline');
    return PendingReminders(forms: items, mcqs: mcqs);
  }
}

class _FixedQuiz extends StateNotifier<GrandQuizState>
    implements GrandQuizNotifier {
  _FixedQuiz() : super(const GrandQuizState());

  @override
  Future<void> loadQuizInfo({bool forceRefresh = false}) async {}

  @override
  Future<void> refresh() async {}

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FixedNotifications extends UserNotificationsNotifier {
  @override
  UserNotificationsState build() => const UserNotificationsState();

  var loaded = 0;

  @override
  Future<void> fetchNotifications({bool refresh = false}) async => loaded++;
}

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

class _FixedRecent extends RecentActionsNotifier {
  _FixedRecent(List<RecentAction> events) : super(RecentActionsStore(), null) {
    state = events;
  }
}

ClassModel _class(int id, String name, {String? role, bool mcqAdmin = false}) =>
    ClassModel(
      id: id,
      code: 'C$id',
      name: name,
      level: 1,
      gender: 1,
      status: 'active',
      role: role,
      mcqAdmin: mcqAdmin,
    );

ThisWeek _week(int flagged) => ThisWeek(
  gender: 1,
  weekFrom: '2026-10-11',
  weekTo: '2026-10-17',
  summary: ThisWeekSummary(
    met: 3,
    total: 4,
    formsMissing: 0,
    attendance: 0.6,
    flagged: flagged,
  ),
  cform: const [],
  conduction: const [],
  attendance: const [],
  alignment: const [],
);

final _emptyCalendar = EventCalendar(
  fetchedAt: DateTime.utc(2027),
  calendars: const [],
  events: const [],
  classes: const [exampleClass],
);

const _article = TsrArticle(slug: 'a', title: 'An article');
const _video = TsrYouTubeVideo(
  id: '1',
  videoId: 'v1',
  title: 'A video',
  youtubeLink: 'https://example.com/v1',
);

const _articleArgs = (limit: 5, offset: 0, category: null, search: null);
const _videoArgs = (limit: 5, offset: 0);

Widget _home({
  AuthState? auth,
  List<ClassModel> classes = const [],
  ClassesState? classesState,
  List<String> permissions = const [],
  PermissionScopes scopes = const PermissionScopes(),
  int? flagged,
  Future<TsrArticlesResponse> Function()? articles,
  Future<TsrYouTubeResponse> Function()? videos,
  _FixedClasses? classesNotifier,
  bool permissionsRefreshFails = false,
  _FakePendingForms? pendingForms,
  List<Override> extraOverrides = const [],
  FakeRepository? calendar,
  _FixedNotifications? notifications,
}) {
  tz_data.initializeTimeZones();
  return ProviderScope(
    key: UniqueKey(),
    overrides: [
      ...extraOverrides,
      pendingFormsRepositoryProvider.overrideWithValue(
        pendingForms ?? _FakePendingForms(const []),
      ),
      isOfflineProvider.overrideWith(_Online.new),
      eventCalendarRepositoryFactoryProvider.overrideWithValue(
        (_) => calendar ?? FakeRepository(_emptyCalendar),
      ),
      calendarChoicesStoreFactoryProvider.overrideWithValue(
        (_) => FakeChoices(),
      ),
      authStateProvider.overrideWith((ref) => _FixedAuth(auth)),
      grandQuizProvider.overrideWith((ref) => _FixedQuiz()),
      userNotificationsProvider.overrideWith(
        () => notifications ?? _FixedNotifications(),
      ),
      recentActionsProvider.overrideWith(
        (ref) => _FixedRecent([
          RecentAction(
            kind: RecentActionKind.thisWeek,
            classId: null,
            at: DateTime.now(),
          ),
        ]),
      ),
      classesProvider.overrideWith(
        (ref) =>
            classesNotifier ??
            _FixedClasses(classesState ?? ClassesState(classes: classes)),
      ),
      permissionsProvider.overrideWith(
        (ref) => _FixedPermissions(
          permissions,
          scopes,
          refreshFails: permissionsRefreshFails,
        ),
      ),
      thisWeekProvider.overrideWith((ref, _) async => _week(flagged ?? 0)),
      tsrArticlesProvider(_articleArgs).overrideWith(
        (ref) =>
            articles?.call() ??
            Future.value(const TsrArticlesResponse(articles: [_article])),
      ),
      tsrYouTubeProvider(_videoArgs).overrideWith(
        (ref) =>
            videos?.call() ??
            Future.value(const TsrYouTubeResponse(videos: [_video])),
      ),
    ],
    child: MaterialApp.router(
      routerConfig: GoRouter(
        routes: [
          GoRoute(
            path: '/',
            builder: (_, _) => const Scaffold(body: HomeScreen()),
          ),
          for (final path in [
            '/articles',
            '/videos',
            '/classes',
            '/classes/1/dashboard',
            '/classes/1/guide',
            '/classes/1/conduction',
            '/classes/2/conduction',
            '/classes/1/mcq/manage/77/scores',
            '/calendar',
            '/video-guides',
          ])
            GoRoute(
              path: path,
              builder: (_, _) => Scaffold(body: Text('screen $path')),
            ),
        ],
      ),
    ),
  );
}

Future<void> _pump(
  WidgetTester tester,
  Widget home, {
  Size window = const Size(800, 6000),
}) async {
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(home);
  await tester.pumpAndSettle();
}

double _top(WidgetTester tester, Finder finder) => tester.getTopLeft(finder).dy;

/// The pull itself is Flutter's; this runs what the pull runs.
Future<void> _pullToRefresh(WidgetTester tester) async {
  final indicator = tester.state<RefreshIndicatorState>(
    find.byType(RefreshIndicator),
  );
  unawaited(indicator.show());
  await tester.pumpAndSettle();
}

void main() {
  const teacher = ['sessions:create:taught', 'notifications:send:taught'];
  const reports = 'reports:read:gender';

  testWidgets('nobody signed in: Home asks for no notifications', (
    tester,
  ) async {
    final guest = _FixedNotifications();
    await _pump(
      tester,
      _home(
        auth: const AuthState(status: AuthStatus.unauthenticated),
        notifications: guest,
      ),
    );
    await _pullToRefresh(tester);
    expect(guest.loaded, 0);

    final member = _FixedNotifications();
    await _pump(tester, _home(notifications: member));
    expect(member.loaded, 1);
    await _pullToRefresh(tester);
    expect(member.loaded, 2);
  });

  testWidgets('on the web the app download card sits below the banner', (
    tester,
  ) async {
    await _pump(
      tester,
      _home(
        extraOverrides: [
          isWebBuildProvider.overrideWithValue(true),
          appVersionBodyProvider.overrideWithValue(
            () async => {
              'android': {'storeUrl': 'https://play.example.invalid/x'},
            },
          ),
        ],
      ),
    );

    expect(
      _top(tester, find.text('Get the mobile app')),
      greaterThan(_top(tester, find.text('The Strong Rope'))),
    );
    expect(find.text('Google Play'), findsOneWidget);
  });

  testWidgets('off the web Home has no app download card', (tester) async {
    await _pump(tester, _home());

    expect(find.text('Get the mobile app'), findsNothing);
  });

  testWidgets('pull to refresh says so when the permissions check works', (
    tester,
  ) async {
    await _pump(tester, _home());
    await _pullToRefresh(tester);

    expect(find.text('Home data refreshed'), findsOneWidget);
  });

  testWidgets('pull to refresh reports a failed permissions check', (
    tester,
  ) async {
    await _pump(tester, _home(permissionsRefreshFails: true));
    await _pullToRefresh(tester);

    expect(find.text('Home data refreshed'), findsNothing);
    expect(find.textContaining('Could not check'), findsOneWidget);
    expect(find.text('What you can see may be out of date.'), findsOneWidget);
  });

  for (final size in [tabletLandscape, tabletPortrait]) {
    testWidgets('on a $size tablet the content is capped and centred', (
      tester,
    ) async {
      await _pump(
        tester,
        _home(classes: [_class(1, 'Alpha', role: 'attending')]),
      );
      setWindow(tester, size);
      await tester.pumpAndSettle();

      expectContentCapped(tester);
    });
  }

  group('on a wide window of the web or a desktop app (LAYOUT-R5)', () {
    Widget wideHome() => _home(
      classes: [_class(1, 'Alpha', role: 'attending')],
      scopes: const PermissionScopes(enrolled: [1]),
      extraOverrides: [wideLayoutPlatformProvider.overrideWithValue(true)],
    );
    double left(WidgetTester tester, String text) =>
        tester.getTopLeft(find.text(text)).dx;

    testWidgets('the articles and videos sit beside the member\'s sections', (
      tester,
    ) async {
      await _pump(tester, wideHome(), window: const Size(1280, 4000));

      expect(
        left(tester, 'Latest Articles'),
        greaterThan(left(tester, 'My Classes') + 400),
      );
      expect(left(tester, 'Latest Videos'), left(tester, 'Latest Articles'));
      expect(
        left(tester, 'Test Member'),
        lessThan(100),
        reason: 'the header starts where the sections do, not centred',
      );
      expect(
        _top(tester, find.text('Latest Videos')),
        greaterThan(_top(tester, find.text('Latest Articles'))),
      );
      expect(
        _top(tester, find.text('Latest Articles')),
        lessThan(_top(tester, find.text('My Classes'))),
      );
    });

    testWidgets('an extra wide window gives the videos a third column', (
      tester,
    ) async {
      await _pump(tester, wideHome(), window: const Size(2560, 4000));

      expect(
        left(tester, 'Latest Articles'),
        greaterThan(left(tester, 'My Classes') + 400),
      );
      expect(
        left(tester, 'Latest Videos'),
        greaterThan(left(tester, 'Latest Articles') + 400),
      );
    });

    testWidgets('a window under 1200 keeps the one capped column', (
      tester,
    ) async {
      await _pump(tester, wideHome(), window: const Size(1199, 6000));

      expect(left(tester, 'Latest Articles'), left(tester, 'My Classes'));
      expectContentCapped(tester);
    });
  });

  group('the video guides (issue 612)', () {
    Widget home(FakeVideoGuides guides) => _home(
      extraOverrides: [videoGuidesRepositoryProvider.overrideWithValue(guides)],
    );

    testWidgets('a person with a guide and no class is offered the page', (
      tester,
    ) async {
      await _pump(tester, home(FakeVideoGuides([classFormsGuide])));

      expect(find.text('My Classes'), findsNothing);
      await tester.tap(find.text('Video guides'));
      await tester.pumpAndSettle();

      expect(find.text('screen /video-guides'), findsOneWidget);
    });

    testWidgets('no guide, or a failed list, shows no link and no error', (
      tester,
    ) async {
      for (final guides in [
        FakeVideoGuides(),
        FakeVideoGuides([classFormsGuide])..down = true,
      ]) {
        await _pump(tester, home(guides));

        expect(guides.asked, 1);
        expect(find.text('Video guides'), findsNothing);
        expect(find.textContaining('went wrong'), findsNothing);
      }
    });
  });

  group('the card of today (issue 441)', () {
    const tile = ValueKey('home_calendar');

    testWidgets('a member with no classes sees it and no class alerts', (
      tester,
    ) async {
      await _pump(tester, _home());

      expect(find.byKey(tile), findsOneWidget);
      expect(find.text('My class alerts'), findsNothing);
    });

    testWidgets('it sits above My class alerts', (tester) async {
      await _pump(
        tester,
        _home(
          classes: [_class(1, 'Alpha', role: 'attending')],
          scopes: const PermissionScopes(enrolled: [1]),
        ),
      );

      expect(
        _top(tester, find.byKey(tile)),
        lessThan(_top(tester, find.text('My class alerts'))),
      );
    });

    testWidgets('a tap opens the calendar', (tester) async {
      await _pump(tester, _home());

      await tester.tap(find.byKey(tile));
      await tester.pumpAndSettle();

      expect(find.text('screen /calendar'), findsOneWidget);
    });

    testWidgets('pull to refresh fetches the calendar too', (tester) async {
      final calendar = FakeRepository(_emptyCalendar);
      await _pump(tester, _home(calendar: calendar));
      expect(calendar.fetched, 1);
      await _pullToRefresh(tester);
      expect(calendar.fetched, 2);
    });

    testWidgets('TC-CAL-R60-02 a calendar that cannot be read is no error of '
        'Home', (tester) async {
      final calendar = FakeRepository(null)..failure = StateError('offline');
      await _pump(tester, _home(calendar: calendar));
      expect(find.text('Open the calendar'), findsOneWidget);
      await _pullToRefresh(tester);
      expect(find.text('Home data refreshed'), findsOneWidget);
    });

    testWidgets('a guest does not see it', (tester) async {
      await _pump(
        tester,
        _home(auth: const AuthState(status: AuthStatus.guest)),
      );

      expect(find.byKey(tile), findsNothing);
    });
  });

  testWidgets('sections appear in the order header to videos', (tester) async {
    await _pump(
      tester,
      _home(
        classes: [_class(1, 'Alpha', role: 'attending')],
        permissions: const [reports],
        scopes: const PermissionScopes(gender: 1, enrolled: [1]),
        flagged: 2,
      ),
    );

    final order = [
      find.text('Test Member'),
      find.text('Connect with the teachings of Ahlul Bayt (a.s.)'),
      find.textContaining('This week: 2 classes'),
      find.text('Jump back in'),
      find.text('My Classes'),
      find.text('Latest Articles'),
      find.text('Latest Videos'),
    ];
    for (final finder in order) {
      expect(finder, findsOneWidget);
    }
    final tops = [for (final f in order) _top(tester, f)];
    expect(tops, orderedEquals([...tops]..sort()));
  });

  testWidgets('a teacher sees the teaching shortcuts and a student does not', (
    tester,
  ) async {
    await _pump(
      tester,
      _home(
        classes: [_class(1, 'Alpha', role: 'conducting')],
        permissions: teacher,
        scopes: const PermissionScopes(taught: [1]),
      ),
    );
    expect(find.text('Record conduction'), findsOneWidget);
    expect(find.text('Class announcement'), findsOneWidget);

    await _pump(
      tester,
      _home(
        classes: [_class(1, 'Alpha', role: 'attending')],
        scopes: const PermissionScopes(enrolled: [1]),
      ),
    );
    expect(find.text('Record conduction'), findsNothing);
    expect(find.text('Class announcement'), findsNothing);
  });

  testWidgets('empty sections say so and every link reaches its screen', (
    tester,
  ) async {
    const enrolled = PermissionScopes(enrolled: [1]);
    for (final link in [
      ('See classes', '/classes'),
      ('Browse articles', '/articles'),
      ('Browse videos', '/videos'),
    ]) {
      await _pump(
        tester,
        _home(
          scopes: enrolled,
          articles: () async => const TsrArticlesResponse(articles: []),
          videos: () async => const TsrYouTubeResponse(videos: []),
        ),
      );
      expect(find.text('No Classes Yet'), findsOneWidget);
      expect(find.text('No articles yet'), findsOneWidget);
      expect(find.text('No videos yet'), findsOneWidget);

      await tester.ensureVisible(find.text(link.$1));
      await tester.tap(find.text(link.$1));
      await tester.pumpAndSettle();
      expect(find.text('screen ${link.$2}'), findsOneWidget);
    }
  });

  testWidgets('HOME-R3 Guide opens the level guide, the card the dashboard', (
    tester,
  ) async {
    await _pump(
      tester,
      _home(classes: [_class(1, 'Alpha', role: 'conducting')]),
    );
    final guide = find.byKey(const ValueKey('home-class-guide-1'));
    expect(find.descendant(of: guide, matching: find.text('Guide')), findsOne);
    expect(find.byTooltip('Read the level guide'), findsOneWidget);
    expect(tester.getSize(guide).height, greaterThanOrEqualTo(48));

    await tester.tap(guide);
    await tester.pumpAndSettle();
    expect(find.text('screen /classes/1/guide'), findsOneWidget);

    await _pump(
      tester,
      _home(classes: [_class(1, 'Alpha', role: 'conducting')]),
    );
    await tester.tap(find.text('Level 1'));
    await tester.pumpAndSettle();
    expect(find.text('screen /classes/1/dashboard'), findsOneWidget);
  });

  testWidgets('HOME-R3 every class card has a Guide button', (tester) async {
    await _pump(
      tester,
      _home(
        classes: [
          _class(1, 'Alpha', role: 'conducting'),
          _class(2, 'Beta', role: 'attending'),
        ],
      ),
    );
    expect(find.text('Guide'), findsNWidgets(2));
  });

  testWidgets('HOME-R3 Guide fits the wide window column', (tester) async {
    await _pump(
      tester,
      _home(classes: [_class(1, 'Alpha', role: 'conducting')]),
      window: const Size(1400, 6000),
    );
    expect(find.text('Guide'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets(
    'HOME-R4 a member who is not enrolled sees no My Classes section',
    (tester) async {
      await _pump(tester, _home());
      expect(find.text('My Classes'), findsNothing);
      expect(find.text('No Classes Yet'), findsNothing);
    },
  );

  testWidgets('one failing section shows Retry and leaves the others', (
    tester,
  ) async {
    await _pump(
      tester,
      _home(
        classes: [_class(1, 'Alpha', role: 'attending')],
        articles: () async => throw Exception('boom'),
      ),
    );

    expect(find.text('Retry'), findsOneWidget);
    expect(find.text('Latest Articles'), findsOneWidget);
    expect(find.text('A video'), findsOneWidget);
    expect(find.text('Level 1'), findsOneWidget);
  });

  testWidgets('a failed My Classes shows Retry and the content below stays', (
    tester,
  ) async {
    final classes = _FixedClasses(const ClassesState(error: 'No connection'));
    await _pump(
      tester,
      _home(
        classesNotifier: classes,
        scopes: const PermissionScopes(enrolled: [1]),
      ),
    );

    expect(find.text('Retry'), findsOneWidget);
    expect(find.text('A video'), findsOneWidget);
    expect(find.text('An article'), findsOneWidget);

    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();
    expect(classes.refreshed, 1);
  });

  testWidgets('classes needing attention show the banner with a count', (
    tester,
  ) async {
    await _pump(
      tester,
      _home(
        permissions: const [reports],
        scopes: const PermissionScopes(gender: 1),
        flagged: 3,
      ),
    );
    expect(find.text('This week: 3 classes need attention'), findsOneWidget);
    expect(find.byIcon(Icons.notification_important_rounded), findsOneWidget);
    expect(find.byIcon(Icons.task_alt_rounded), findsNothing);
  });

  test('the attention colour is at least 3:1 on the banner fill', () {
    final fill = Color.alphaBlend(
      AppTheme.warningStrong.withValues(alpha: 0.12),
      Colors.white,
    );
    double ratio(Color a, Color b) {
      final la = a.computeLuminance();
      final lb = b.computeLuminance();
      final hi = la > lb ? la : lb;
      final lo = la > lb ? lb : la;
      return (hi + 0.05) / (lo + 0.05);
    }

    expect(ratio(AppTheme.warningStrong, fill), greaterThanOrEqualTo(3));
  });

  testWidgets('all clear shows no attention banner', (tester) async {
    await _pump(
      tester,
      _home(
        permissions: const [reports],
        scopes: const PermissionScopes(gender: 1),
        flagged: 0,
      ),
    );
    expect(find.text('This week: all clear'), findsOneWidget);
    expect(find.byIcon(Icons.notification_important_rounded), findsNothing);
  });

  group('Home pending forms reminder', () {
    final teaching = _class(1, 'Alpha', role: 'conducting');

    testWidgets(
      'HOME-R5 a teacher sees the class and its count above My Classes',
      (tester) async {
        final fake = _FakePendingForms(const [
          PendingClassForms(
            classId: 1,
            code: 'C1',
            levelName: 'MIQDAD',
            formsPending: 2,
          ),
        ]);
        await _pump(tester, _home(classes: [teaching], pendingForms: fake));

        expect(find.text('C1: 2 forms pending'), findsOneWidget);
        expect(
          _top(tester, find.text('C1: 2 forms pending')),
          lessThan(_top(tester, find.text('My Classes'))),
        );
      },
    );

    testWidgets('TC-PCF-R1-02 the card shows the dates it counts', (
      tester,
    ) async {
      final fake = _FakePendingForms([
        PendingClassForms(
          classId: 1,
          code: 'C1',
          levelName: 'MIQDAD',
          formsPending: 3,
          dates: [
            DateTime(2026, 12, 2),
            DateTime(2026, 12, 9),
            DateTime(2026, 12, 16),
          ],
        ),
      ]);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(find.text('C1: 3 forms pending'), findsOneWidget);
      expect(find.text('2 Dec, 9 Dec, 16 Dec'), findsOneWidget);
    });

    testWidgets('HOME-R5 one form is singular', (tester) async {
      final fake = _FakePendingForms(const [
        PendingClassForms(
          classId: 1,
          code: 'C1',
          levelName: 'MIQDAD',
          formsPending: 1,
        ),
      ]);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(find.text('C1: 1 form pending'), findsOneWidget);
    });

    testWidgets('HOME-R6 a class admin is asked and sees the reminder', (
      tester,
    ) async {
      final fake = _FakePendingForms(const [
        PendingClassForms(
          classId: 2,
          code: 'C2',
          levelName: 'MIQDAD',
          formsPending: 3,
        ),
      ]);
      await _pump(
        tester,
        _home(
          classes: [_class(2, 'Beta', role: 'attending', mcqAdmin: true)],
          pendingForms: fake,
        ),
      );

      expect(fake.calls, 1);
      expect(find.text('C2: 3 forms pending'), findsOneWidget);
    });

    testWidgets('HOME-R7 a tap opens that class\'s conduction forms', (
      tester,
    ) async {
      final fake = _FakePendingForms(const [
        PendingClassForms(
          classId: 2,
          code: 'C2',
          levelName: 'MIQDAD',
          formsPending: 3,
        ),
      ]);
      await _pump(
        tester,
        _home(
          classes: [
            teaching,
            _class(2, 'Beta', role: 'conducting'),
          ],
          pendingForms: fake,
        ),
      );

      await tester.tap(find.text('C2: 3 forms pending'));
      await tester.pumpAndSettle();

      expect(find.text('screen /classes/2/conduction'), findsOneWidget);
    });

    testWidgets('HOME-R9 a member who only attends is not asked at all', (
      tester,
    ) async {
      final fake = _FakePendingForms(const []);
      await _pump(
        tester,
        _home(
          classes: [_class(1, 'Alpha', role: 'attending')],
          pendingForms: fake,
        ),
      );

      expect(fake.calls, 0);
    });

    testWidgets('HOME-R10 nothing pending shows no reminder', (tester) async {
      final fake = _FakePendingForms(const []);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(fake.calls, 1);
      expect(find.textContaining('pending'), findsNothing);
      expect(find.text('My Classes'), findsOneWidget);
    });

    testWidgets('a failed call shows nothing and Home still works', (
      tester,
    ) async {
      final fake = _FakePendingForms(const [], fails: true);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(fake.calls, 1);
      expect(find.textContaining('pending'), findsNothing);
      expect(find.text('My Classes'), findsOneWidget);
    });

    testWidgets('pull to refresh asks again', (tester) async {
      final fake = _FakePendingForms(const []);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));
      await _pullToRefresh(tester);

      expect(fake.calls, 2);
    });
  });

  group('Home pending MCQs reminder', () {
    final teaching = _class(1, 'Alpha', role: 'conducting');
    const mcq = PendingMcq(
      classId: 1,
      code: 'C1',
      quizId: 77,
      name: 'Wudu basics',
      notAttempted: 4,
    );

    testWidgets('HOME-R11 shows the class code, the MCQ and the count', (
      tester,
    ) async {
      final fake = _FakePendingForms(const [], mcqs: const [mcq]);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(
        find.text('C1: Wudu basics: 4 students have not attempted'),
        findsOneWidget,
      );
      expect(
        _top(tester, find.textContaining('Wudu basics')),
        lessThan(_top(tester, find.text('My Classes'))),
      );
    });

    testWidgets('HOME-R11 one student is singular', (tester) async {
      final fake = _FakePendingForms(
        const [],
        mcqs: const [
          PendingMcq(
            classId: 1,
            code: 'C1',
            quizId: 77,
            name: 'Wudu basics',
            notAttempted: 1,
          ),
        ],
      );
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(
        find.text('C1: Wudu basics: 1 student has not attempted'),
        findsOneWidget,
      );
    });

    testWidgets('HOME-R11 the MCQ rows sit under the form rows', (
      tester,
    ) async {
      final fake = _FakePendingForms(
        const [
          PendingClassForms(
            classId: 1,
            code: 'C1',
            levelName: 'MIQDAD',
            formsPending: 2,
          ),
        ],
        mcqs: const [mcq],
      );
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      expect(
        _top(tester, find.text('C1: 2 forms pending')),
        lessThan(_top(tester, find.textContaining('Wudu basics'))),
      );
    });

    testWidgets('HOME-R12 a tap opens that MCQ\'s scores', (tester) async {
      final fake = _FakePendingForms(const [], mcqs: const [mcq]);
      await _pump(tester, _home(classes: [teaching], pendingForms: fake));

      await tester.tap(find.textContaining('Wudu basics'));
      await tester.pumpAndSettle();

      expect(
        find.text('screen /classes/1/mcq/manage/77/scores'),
        findsOneWidget,
      );
    });

    test('an older API with no mcqs list reads as none', () {
      final reminders = PendingReminders.fromJson({
        'items': [
          {
            'classId': 1,
            'code': 'C1',
            'levelName': 'MIQDAD',
            'formsPending': 2,
          },
        ],
      });

      expect(reminders.forms, hasLength(1));
      expect(reminders.mcqs, isEmpty);
    });
  });
}
