import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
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

/// The event calendar (issue 407) opens for a guest too: the screen itself
/// invites them to sign in, so the router must not send them to the sign-in
/// screen.
void main() {
  test('a guest who opens /calendar stays there', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);
    final ref = container.read(Provider((r) => r));

    final to = handleRedirect(
      ref,
      const AuthState(status: AuthStatus.guest),
      PermissionsState(),
      _FakeState(AppRoutes.eventCalendar),
    );

    expect(to, isNull);
    expect(AppRoutes.eventCalendar, '/calendar');
  });
}
