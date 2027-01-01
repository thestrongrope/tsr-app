import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/core/version/store_links.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/providers/connected_apps_provider.dart';
import 'package:the_strong_rope/features/connected_apps/screens/connect_screen.dart';

import 'fakes.dart';

class _FakeState implements GoRouterState {
  _FakeState(String location)
    : matchedLocation = Uri.parse(location).path,
      uri = Uri.parse(location);

  @override
  final String matchedLocation;

  @override
  final Uri uri;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// TC-REP-R83-01 (app part): the request survives sign-in.
void main() {
  const link = '/connect?request=req1';
  final permissions = PermissionsState(
    payload: const PermissionsPayload(
      version: 4,
      permissions: [],
      scopes: PermissionScopes(),
      issuedAt: '',
    ),
  );

  test('TC-REP-R180 the list of changes needs sign-in and Back leads to '
      'Connected apps', () {
    expect(AppRoutes.connectedChanges, '/me/connected-apps/changes');
    expect(AppRoutes.isPublicRoute(AppRoutes.connectedChanges), isFalse);
    expect(AppRoutes.buildNavigationStack(AppRoutes.connectedChanges), [
      AppRoutes.home,
      AppRoutes.me,
      AppRoutes.connectedApps,
      AppRoutes.connectedChanges,
    ]);
  });

  test('TC-REP-R83-01 the Allow page is a kept link and not public', () {
    expect(AppRoutes.isConnectLink(link), isTrue);
    expect(AppRoutes.isConnectLink('/connect'), isTrue);
    expect(AppRoutes.isConnectLink('/connected'), isFalse);
    expect(AppRoutes.isAppLink(link), isTrue);
    expect(AppRoutes.isPublicRoute('/connect'), isFalse);
  });

  test('TC-REP-R83-01 the route table builds both pages', () {
    List<GoRoute> flat(List<RouteBase> routes) => [
      for (final r in routes) ...[
        if (r is GoRoute) r,
        if (r is StatefulShellRoute)
          for (final b in r.branches) ...flat(b.routes),
        if (r is! StatefulShellRoute) ...flat(r.routes),
      ],
    ];
    final paths = flat(buildRoutes(NavigatorObserver.new)).map((r) => r.path);

    expect(paths, contains(AppRoutes.connect));
    expect(paths, contains(AppRoutes.connectedApps));
    expect(AppRoutes.meScreens, contains(AppRoutes.connectedApps));
  });

  group('TC-REP-R83-01 the redirect keeps the request', () {
    late ProviderContainer container;
    late Ref ref;

    setUp(() {
      container = ProviderContainer(
        overrides: [isWebBuildProvider.overrideWithValue(false)],
      );
      addTearDown(container.dispose);
      Ref? captured;
      container.read(
        Provider((r) {
          captured = r;
          return null;
        }),
      );
      ref = captured!;
    });

    String? redirect(AuthState auth, PermissionsState perms, String location) =>
        handleRedirect(ref, auth, perms, _FakeState(location));

    test('while auth loads, on a phone too', () {
      redirect(
        const AuthState(status: AuthStatus.loading),
        PermissionsState(),
        link,
      );
      expect(container.read(pendingDeepLinkProvider), link);
    });

    test('cold start, signed out: to sign-in', () {
      container.read(pendingDeepLinkProvider.notifier).setPendingLink(link);
      final to = redirect(
        const AuthState(status: AuthStatus.guest),
        PermissionsState(),
        AppRoutes.splash,
      );
      expect(to, AppRoutes.login);
      expect(container.read(pendingDeepLinkProvider), link);
    });

    test('a new member comes to it once the profile is complete', () async {
      container.read(pendingDeepLinkProvider.notifier).setPendingLink(link);
      final to = redirect(
        FakeAuth.signedIn(1),
        permissions,
        AppRoutes.profileCompletion,
      );
      expect(to, link);
      await pumpEventQueue();
    });
  });

  for (final web in [true, false]) {
    testWidgets('TC-REP-R83-01 signed out: sign in and come back to the '
        'request, also after using another account (web: $web)', (
      tester,
    ) async {
      final auth = FakeAuth(const AuthState(status: AuthStatus.guest));
      final repository = FakeRepository();
      final container = ProviderContainer(
        overrides: [
          isWebBuildProvider.overrideWithValue(web),
          authStateProvider.overrideWith((ref) => auth),
          connectedAppsRepositoryProvider.overrideWithValue(repository),
        ],
      );
      addTearDown(container.dispose);
      final refresh = ValueNotifier(0);
      final router = Provider(
        (ref) => GoRouter(
          initialLocation: AppRoutes.home,
          refreshListenable: refresh,
          redirect: (_, s) =>
              handleRedirect(ref, ref.read(authStateProvider), permissions, s),
          routes: [
            GoRoute(
              path: AppRoutes.splash,
              builder: (_, _) => const Scaffold(body: Text('splash')),
            ),
            GoRoute(
              path: AppRoutes.login,
              builder: (_, _) => const Scaffold(body: Text('login')),
            ),
            GoRoute(
              path: AppRoutes.home,
              builder: (_, _) => const Scaffold(body: Text('home')),
            ),
            GoRoute(
              path: AppRoutes.connect,
              builder: (_, s) =>
                  ConnectScreen(requestId: s.uri.queryParameters['request']),
            ),
          ],
        ),
      );
      final sub = container.listen(
        authStateProvider,
        (_, _) => refresh.value++,
      );
      addTearDown(sub.close);

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: MaterialApp.router(routerConfig: container.read(router)),
        ),
      );
      await tester.pumpAndSettle();
      container.read(router).go(link);
      await tester.pumpAndSettle();
      expect(find.text('login'), findsOneWidget);
      expect(repository.asked, isEmpty);

      auth.enter(1);
      await tester.pumpAndSettle();
      expect(find.textContaining('Signed in as Member 1'), findsOneWidget);
      expect(repository.asked, ['request req1']);
      expect(container.read(pendingDeepLinkProvider), isNull);

      await tester.tap(find.text('Use another account'));
      await tester.pumpAndSettle();
      expect(find.text('login'), findsOneWidget);
      expect(container.read(pendingDeepLinkProvider), link);

      auth.enter(2);
      await tester.pumpAndSettle();
      expect(find.textContaining('Signed in as Member 2'), findsOneWidget);
      expect(repository.posted, isEmpty);
    });
  }
}
