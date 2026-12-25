import 'dart:async';
import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_core_platform_interface/test.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/core/version/version_provider.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/calendar/calendar_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/feedback/providers/feedback_queue_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/notification_target.dart';
import 'package:the_strong_rope/main.dart';

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

class _EmptyConductionQueue extends ConductionQueueNotifier {
  @override
  build() => [];
}

class _EmptyFeedbackQueue extends FeedbackQueueNotifier {
  @override
  build() => [];
}

class _EmptyCalendar extends CalendarNotifier {
  @override
  build() => const AsyncValue.data(null);
}

class _Auth extends StateNotifier<AuthState> implements AuthNotifier {
  _Auth() : super(const AuthState(status: AuthStatus.loading));

  void become(AuthStatus status) => state = AuthState(status: status);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// A member whose permissions were saved on the phone.
const _cached = PermissionsPayload(
  version: 4,
  permissions: [],
  scopes: PermissionScopes(),
  issuedAt: '',
);

List<RouteBase> _plainPages(NavigatorObserver Function() _) => [
  for (final p in [
    '/',
    '/home',
    '/login',
    '/join/:c',
    '/articles/:c',
    '/classes',
  ])
    GoRoute(
      path: p,
      builder: (_, s) => Scaffold(body: Text('AT ${s.uri}')),
    ),
];

Future<void> _open(WidgetTester t, String location) async {
  await t.binding.defaultBinaryMessenger.handlePlatformMessage(
    'flutter/navigation',
    const JSONMethodCodec().encodeMethodCall(
      MethodCall('pushRouteInformation', {'location': location, 'state': null}),
    ),
    (_) {},
  );
  await t.pump();
}

/// The launch link and later links through the app's own router, which is
/// built anew when who is signed in changes.
void main() {
  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    setupFirebaseCoreMocks();
    await Firebase.initializeApp();
  });

  late Completer<void> init;
  late _Auth auth;
  late PermissionsNotifier permissions;
  late ProviderContainer container;

  Future<void> start(
    WidgetTester t, {
    String? launch,
    bool member = false,
  }) async {
    if (launch != null) {
      t.platformDispatcher.defaultRouteNameTestValue = launch;
      addTearDown(t.platformDispatcher.clearDefaultRouteNameTestValue);
    }
    init = Completer();
    auth = _Auth();
    permissions = PermissionsNotifier();
    if (member) permissions.state = const PermissionsState(payload: _cached);
    container = ProviderContainer(
      retry: (_, _) => null,
      overrides: [
        appInitializationProvider.overrideWith((_) => init.future),
        versionCheckProvider.overrideWith(
          (_) => Completer<VersionCheck>().future,
        ),
        isOfflineProvider.overrideWith(_Online.new),
        conductionQueueProvider.overrideWith(_EmptyConductionQueue.new),
        feedbackQueueProvider.overrideWith(_EmptyFeedbackQueue.new),
        calendarProvider.overrideWith(_EmptyCalendar.new),
        notificationTapProvider.overrideWithValue(null),
        authStateProvider.overrideWith((_) => auth),
        permissionsProvider.overrideWith((_) => permissions),
        routeTableProvider.overrideWithValue(_plainPages),
      ],
    );
    addTearDown(container.dispose);
    await t.pumpWidget(
      UncontrolledProviderScope(container: container, child: const TSRApp()),
    );
    t.takeException();
  }

  Future<void> boot(WidgetTester t) async {
    init.complete();
    await t.pump();
    await t.pump();
    await t.pump();
  }

  Future<void> settle(WidgetTester t, AuthStatus status) async {
    auth.become(status);
    await t.pumpAndSettle();
  }

  void expectAt(String location) {
    expect(find.text('AT $location'), findsOneWidget);
    expect(container.read(pendingDeepLinkProvider), isNull);
  }

  testWidgets('a guest: the newest link wins over the launch link, once', (
    t,
  ) async {
    await start(t, launch: '/join/A');
    await _open(t, '/join/B');
    await boot(t);
    await settle(t, AuthStatus.unauthenticated);
    expectAt('/join/B');

    await settle(t, AuthStatus.authenticated);
    expect(find.textContaining('/join/'), findsNothing);
  });

  testWidgets('a member with saved permissions: the newest link wins', (
    t,
  ) async {
    await start(t, launch: '/join/A', member: true);
    await _open(t, '/join/B');
    await boot(t);
    await settle(t, AuthStatus.authenticated);
    expectAt('/join/B');
  });

  testWidgets('a link that arrives once the router exists wins too', (t) async {
    await start(t, launch: '/join/A');
    await boot(t);
    await _open(t, '/join/B');
    await settle(t, AuthStatus.unauthenticated);
    expectAt('/join/B');
  });

  testWidgets('the launch link opens, and only once', (t) async {
    await start(t, launch: '/join/A');
    await boot(t);
    await settle(t, AuthStatus.unauthenticated);
    expectAt('/join/A');

    await settle(t, AuthStatus.authenticated);
    expect(find.textContaining('/join/'), findsNothing);
  });

  testWidgets('a full link that arrives before auth settles opens', (t) async {
    await start(t);
    await boot(t);
    await _open(t, 'https://thestrongrope.com/join/B?x=1');
    await settle(t, AuthStatus.unauthenticated);
    expectAt('/join/B?x=1');
  });

  testWidgets('a member with no saved permissions: a link that arrives while '
      'they load opens', (t) async {
    await start(t);
    permissions.state = const PermissionsState(isLoading: true);
    await boot(t);
    await settle(t, AuthStatus.authenticated);
    await _open(t, '/join/B?x=1');
    await t.pumpAndSettle();
    expect(find.text('AT /'), findsOneWidget);

    permissions.state = const PermissionsState(payload: _cached);
    await t.pumpAndSettle();
    expectAt('/join/B?x=1');
  });

  testWidgets('a guest launched by the Classes link is asked to sign in, and '
      'returns to it', (t) async {
    await start(t, launch: '/classes');
    await boot(t);
    await settle(t, AuthStatus.unauthenticated);
    expect(find.text('AT /login'), findsOneWidget);

    permissions.state = const PermissionsState(payload: _cached);
    await settle(t, AuthStatus.authenticated);
    expectAt('/classes');
  });

  testWidgets('a guest at the Classes link with a query is asked to sign in, '
      'and returns to it', (t) async {
    await start(t);
    await boot(t);
    await _open(t, 'https://thestrongrope.com/classes?x=y');
    await settle(t, AuthStatus.unauthenticated);
    expect(find.text('AT /login'), findsOneWidget);

    permissions.state = const PermissionsState(payload: _cached);
    await settle(t, AuthStatus.authenticated);
    expectAt('/classes?x=y');
  });
}
