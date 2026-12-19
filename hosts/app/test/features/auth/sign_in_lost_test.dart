import 'dart:io';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/models/user.dart' as app_user;
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';

class _FakeApiClient extends Fake implements ApiClient {
  bool tokensCleared = false;

  @override
  Future<void> clearTokens() async => tokensCleared = true;
}

/// Lets a test put the notifier in the signed-in state without Firebase.
class _Notifier extends AuthNotifier {
  _Notifier(super.authService);

  void signedIn() =>
      state = state.copyWith(status: AuthStatus.authenticated, error: null);
}

/// A sign-in that can no longer be renewed (a 401 that no fresh token cures)
/// must end the session on the device, so the router shows the sign-in page
/// instead of leaving every screen to fail on its own.
void main() {
  late Directory dir;
  late _FakeApiClient api;
  late ProviderContainer container;
  late _Notifier notifier;

  setUp(() async {
    dir = await Directory.systemTemp.createTemp('sign_in_lost_test');
    Hive.init(dir.path);
    Hive.registerAdapter(app_user.UserAdapter());
    await Hive.openBox<app_user.User>(AppConstants.userBoxKey);
    await Hive.box<app_user.User>(AppConstants.userBoxKey).put(
      'current_user',
      const app_user.User(
        id: 1,
        token: 7,
        email: 'member@example.invalid',
        name: 'Member',
        roleId: 1,
      ),
    );
    // A saved copy of the member's own data, as the app keeps for offline use.
    await Hive.openBox<dynamic>(AppConstants.offlineBoxKey);
    await Hive.box<dynamic>(AppConstants.offlineBoxKey).put('draft', 'mine');
    api = _FakeApiClient();
    container = ProviderContainer(
      overrides: [apiClientProvider.overrideWithValue(api)],
    );
    notifier = _Notifier(
      AuthService(
        container.read(Provider((ref) => ref)),
        signOutOfIdentityProviders: () async {},
      ),
    );
    // Let the start-up check finish (no Firebase in tests: it ends signed out).
    await pumpEventQueue();
  });

  tearDown(() async {
    notifier.dispose();
    container.dispose();
    await Hive.close();
    Hive.resetAdapters();
    await dir.delete(recursive: true);
  });

  test('a signed-in member is signed out on the device', () async {
    notifier.signedIn();

    await notifier.applySignInLost();

    expect(notifier.state.status, AuthStatus.unauthenticated);
    expect(notifier.state.user, isNull);
    expect(api.tokensCleared, isTrue);
    expect(
      Hive.box<app_user.User>(AppConstants.userBoxKey).get('current_user'),
      isNull,
    );
  });

  test(
    'the saved copies of their data leave the device, as on sign-out',
    () async {
      notifier.signedIn();

      await notifier.applySignInLost();

      expect(Hive.box<dynamic>(AppConstants.offlineBoxKey).isEmpty, isTrue);
    },
  );

  test('someone who is not signed in is left as they are', () async {
    expect(notifier.state.status, AuthStatus.unauthenticated);

    await notifier.applySignInLost();

    expect(notifier.state.status, AuthStatus.unauthenticated);
    expect(api.tokensCleared, isFalse);
  });
}
