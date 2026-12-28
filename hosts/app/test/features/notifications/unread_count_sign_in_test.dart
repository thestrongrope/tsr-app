import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';

final _user = StateProvider<User?>((ref) => null);

class _Counting extends UserNotificationsNotifier {
  int asked = 0;

  @override
  Future<int> askUnreadCount() async {
    asked++;
    return 3;
  }
}

/// The server refuses these calls without a sign-in, and each refusal was
/// reported as a failure.
void main() {
  test(
    'nobody signed in: the count is not asked for until someone is',
    () async {
      final notifier = _Counting();
      final container = ProviderContainer(
        overrides: [
          currentUserProvider.overrideWith((ref) => ref.watch(_user)),
          userNotificationsProvider.overrideWith(() => notifier),
        ],
      );
      addTearDown(container.dispose);
      container.listen(unreadNotificationCountProvider, (_, _) {});
      await pumpEventQueue();
      expect(notifier.asked, 0);

      // A sign-up that is not finished has token 0, and an inbox.
      container.read(_user.notifier).state = const User(
        id: 1,
        token: 0,
        email: 'a@example.test',
        name: 'A',
        roleId: 1,
      );
      await pumpEventQueue();
      expect(notifier.asked, 1);
      expect(container.read(unreadNotificationCountProvider), 3);
    },
  );
}
