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
    );

    expect(granted, isTrue);
    expect(registered, ['device-token']);
  });
}
