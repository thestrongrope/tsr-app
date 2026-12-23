import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/core/version/store_links.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';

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

/// A reload in the browser starts the app again at the address in the bar.
/// The app passes through the splash screen while it finds out who is here;
/// on the web it must then return to that address, not to Home (reported
/// 10 Dec 2026). A phone has no address bar and keeps today's rule: only an
/// app link is kept.
void main() {
  const screen = '/classes/12/dashboard';

  const complete = User(
    id: 1,
    token: 1,
    email: 'a@example.com',
    name: 'Member',
    roleId: 0,
    gender: 1,
    ageRange: 2,
    mobile: '123',
    country: 'India',
    state: 'MH',
    city: 'Mumbai',
    language: 1,
    zip: '400001',
  );
  final permissions = PermissionsState(
    payload: const PermissionsPayload(
      version: 4,
      permissions: [],
      scopes: PermissionScopes(),
      issuedAt: '',
    ),
  );

  late ProviderContainer container;
  late Ref ref;

  void start({required bool web}) {
    container = ProviderContainer(
      overrides: [isWebBuildProvider.overrideWithValue(web)],
    );
    Ref? captured;
    container.read(
      Provider((r) {
        captured = r;
        return null;
      }),
    );
    ref = captured!;
  }

  tearDown(() => container.dispose());

  String? redirect(AuthState auth, PermissionsState perms, String location) =>
      handleRedirect(ref, auth, perms, _FakeState(location));

  Future<void> drain() =>
      Future<void>.delayed(const Duration(milliseconds: 10));

  test('web reload: the address is kept while auth loads', () {
    start(web: true);

    final to = redirect(
      const AuthState(status: AuthStatus.loading),
      PermissionsState(),
      screen,
    );

    expect(to, AppRoutes.splash);
    expect(container.read(pendingDeepLinkProvider), screen);
  });

  test('web reload keeps the period and filter of a rows page', () {
    start(web: true);
    const rows =
        '/admin/reports/students/900101/12?from=2026-11-01&to=2026-11-30&show=present';

    redirect(
      const AuthState(status: AuthStatus.loading),
      PermissionsState(),
      rows,
    );

    expect(container.read(pendingDeepLinkProvider), rows);
  });

  test('a phone keeps only an app link while auth loads', () {
    start(web: false);

    redirect(
      const AuthState(status: AuthStatus.loading),
      PermissionsState(),
      screen,
    );

    expect(container.read(pendingDeepLinkProvider), isNull);
  });

  test('web reload, signed in: back to the same screen', () async {
    start(web: true);
    container.read(pendingDeepLinkProvider.notifier).setPendingLink(screen);

    final to = redirect(
      const AuthState(status: AuthStatus.authenticated, user: complete),
      permissions,
      AppRoutes.splash,
    );

    expect(to, screen);
    await drain();
  });

  test('web reload, guest: back to a screen a guest may see', () async {
    start(web: true);
    container
        .read(pendingDeepLinkProvider.notifier)
        .setPendingLink(AppRoutes.search);

    final to = redirect(
      const AuthState(status: AuthStatus.guest),
      PermissionsState(),
      AppRoutes.splash,
    );

    expect(to, AppRoutes.search);
    await drain();
  });

  test('web reload, guest: a members-only screen asks for sign-in and is '
      'kept', () {
    start(web: true);
    container.read(pendingDeepLinkProvider.notifier).setPendingLink(screen);

    final to = redirect(
      const AuthState(status: AuthStatus.guest),
      PermissionsState(),
      AppRoutes.splash,
    );

    expect(to, AppRoutes.login);
    expect(container.read(pendingDeepLinkProvider), screen);
  });
}
