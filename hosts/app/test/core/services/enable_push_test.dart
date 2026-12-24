import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/services/notification_service.dart';

void main() {
  // The OS dialog waits on the member. Sign-in used to give up after five
  // seconds, so a member who read the dialog before tapping Allow was never
  // registered for push.
  testWidgets('an Allow tapped long after the dialog opened still registers', (
    tester,
  ) async {
    final dialog = Completer<AuthorizationStatus>();
    final registered = <String>[];
    bool? granted;

    unawaited(
      enablePush(
        requestPermission: () => dialog.future,
        onGranted: () {},
        getToken: () async => 'device-token',
        register: (token) async {
          registered.add(token);
          return true;
        },
        isCurrent: () => true,
      ).then((value) => granted = value),
    );

    await tester.pump(const Duration(seconds: 30));
    expect(registered, isEmpty);

    dialog.complete(AuthorizationStatus.authorized);
    await tester.pump();

    expect(granted, isTrue);
    expect(registered, ['device-token']);
  });

  testWidgets('a declined dialog registers nothing', (tester) async {
    final registered = <String>[];

    final granted = await enablePush(
      requestPermission: () async => AuthorizationStatus.denied,
      onGranted: () {},
      getToken: () async => 'device-token',
      register: (token) async {
        registered.add(token);
        return true;
      },
      isCurrent: () => true,
    );

    expect(granted, isFalse);
    expect(registered, isEmpty);
  });

  testWidgets('provisional permission registers', (tester) async {
    final registered = <String>[];

    final granted = await enablePush(
      requestPermission: () async => AuthorizationStatus.provisional,
      onGranted: () {},
      getToken: () async => 'device-token',
      register: (token) async {
        registered.add(token);
        return true;
      },
      isCurrent: () => true,
    );

    expect(granted, isTrue);
    expect(registered, ['device-token']);
  });

  // A token minted after sign-out would tie this phone to the member who left.
  testWidgets('a sign-out while the token is fetched registers nothing', (
    tester,
  ) async {
    final token = Completer<String?>();
    final registered = <String>[];
    var signedOut = false;

    final done = enablePush(
      requestPermission: () async => AuthorizationStatus.authorized,
      onGranted: () {},
      getToken: () => token.future,
      register: (token) async {
        registered.add(token);
        return true;
      },
      isCurrent: () => !signedOut,
    );
    await tester.pump();
    signedOut = true;
    token.complete('minted-after-sign-out');

    expect(await done, isFalse);
    expect(registered, isEmpty);
  });

  testWidgets('taps are handled before the server has answered', (
    tester,
  ) async {
    final answer = Completer<bool>();
    var handling = false;

    final done = enablePush(
      requestPermission: () async => AuthorizationStatus.authorized,
      onGranted: () => handling = true,
      getToken: () async => 'device-token',
      register: (_) => answer.future,
      isCurrent: () => true,
    );
    await tester.pump();

    expect(handling, isTrue);
    answer.complete(true);
    expect(await done, isTrue);
  });
}
