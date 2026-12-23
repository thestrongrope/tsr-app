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
        getToken: () async => 'device-token',
        register: (token) async => registered.add(token),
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
      getToken: () async => 'device-token',
      register: (token) async => registered.add(token),
      isCurrent: () => true,
    );

    expect(granted, isFalse);
    expect(registered, isEmpty);
  });

  testWidgets('provisional permission registers', (tester) async {
    final registered = <String>[];

    final granted = await enablePush(
      requestPermission: () async => AuthorizationStatus.provisional,
      getToken: () async => 'device-token',
      register: (token) async => registered.add(token),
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
      getToken: () => token.future,
      register: (token) async => registered.add(token),
      isCurrent: () => !signedOut,
    );
    await tester.pump();
    signedOut = true;
    token.complete('minted-after-sign-out');

    expect(await done, isFalse);
    expect(registered, isEmpty);
  });
}
