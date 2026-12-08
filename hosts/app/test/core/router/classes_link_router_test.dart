import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';

class _FakeState implements GoRouterState {
  _FakeState(this.matchedLocation) : uri = Uri.parse(matchedLocation);

  @override
  final String matchedLocation;

  @override
  final Uri uri;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// The weekly teacher reminder links to https://thestrongrope.com/classes: the
/// app opens at its Classes tab. The operating system hands Flutter the path,
/// so the router sees `/classes`. A signed-out person signs in first and then
/// lands on Classes, not Home.
void main() {
  const link = AppRoutes.classes;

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

  setUp(() {
    container = ProviderContainer();
    Ref? captured;
    container.read(
      Provider((r) {
        captured = r;
        return null;
      }),
    );
    ref = captured!;
  });
  tearDown(() => container.dispose());

  String? redirect(AuthState auth, PermissionsState perms, String location) =>
      handleRedirect(ref, auth, perms, _FakeState(location));

  Future<void> drain() =>
      Future<void>.delayed(const Duration(milliseconds: 10));

  test('the Classes link is an app link; a class path is not', () {
    expect(AppRoutes.isAppLink('/classes'), isTrue);
    expect(AppRoutes.isAppLink('/classes/12/dashboard'), isFalse);
    expect(AppRoutes.isAppLink('/classes-x'), isFalse);
  });

  test('cold start: the Classes link is kept while auth loads', () {
    final to = redirect(
      const AuthState(status: AuthStatus.loading),
      PermissionsState(),
      link,
    );
    expect(to, AppRoutes.splash);
    expect(container.read(pendingDeepLinkProvider), link);
  });

  test('cold start, signed out: asked to sign in, the link is kept', () {
    container.read(pendingDeepLinkProvider.notifier).setPendingLink(link);
    final to = redirect(
      const AuthState(status: AuthStatus.guest),
      PermissionsState(),
      AppRoutes.splash,
    );
    expect(to, AppRoutes.login);
    expect(container.read(pendingDeepLinkProvider), link);
  });

  test('after sign-in the person lands on Classes, not Home', () async {
    container.read(pendingDeepLinkProvider.notifier).setPendingLink(link);
    final to = redirect(
      const AuthState(status: AuthStatus.authenticated, user: complete),
      permissions,
      AppRoutes.login,
    );
    expect(to, link);
    await drain();
  });

  test('cold start, signed in: opens Classes', () async {
    container.read(pendingDeepLinkProvider.notifier).setPendingLink(link);
    final to = redirect(
      const AuthState(status: AuthStatus.authenticated, user: complete),
      permissions,
      AppRoutes.splash,
    );
    expect(to, link);
    await drain();
  });

  test('the app already open, signed in: Classes is shown as it is', () {
    final to = redirect(
      const AuthState(status: AuthStatus.authenticated, user: complete),
      permissions,
      link,
    );
    expect(to, isNull);
  });
}
