import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/main.dart';

/// What iOS sends when a tapped link opens the app.
Future<void> _openLink(WidgetTester tester, String location) async {
  final message = const JSONMethodCodec().encodeMethodCall(
    MethodCall('pushRouteInformation', {'location': location, 'state': null}),
  );
  await tester.binding.defaultBinaryMessenger.handlePlatformMessage(
    'flutter/navigation',
    message,
    (_) {},
  );
  await tester.pump();
}

void main() {
  testWidgets(
    'a link that arrives while the app is starting is kept, not a crash',
    (tester) async {
      final container = ProviderContainer(
        overrides: [
          appInitializationProvider.overrideWith(
            (_) => Completer<void>().future,
          ),
        ],
      );
      addTearDown(container.dispose);
      await tester.pumpWidget(
        UncontrolledProviderScope(container: container, child: const TSRApp()),
      );

      await _openLink(tester, '/mcq/AB12');

      expect(tester.takeException(), isNull);
      expect(container.read(pendingDeepLinkProvider), '/mcq/AB12');
    },
  );

  // The web app starts with the page's address, which is already kept. Flutter
  // also tries each shorter part of it, and `/classes` alone is an app link.
  testWidgets('a reload on a class page is not remembered as Classes', (
    tester,
  ) async {
    const address = '/classes/5/conduction';
    tester.platformDispatcher.defaultRouteNameTestValue = address;
    addTearDown(tester.platformDispatcher.clearDefaultRouteNameTestValue);
    final container = ProviderContainer(
      overrides: [
        appInitializationProvider.overrideWith((_) => Completer<void>().future),
        pendingDeepLinkProvider.overrideWith(
          (_) => PendingDeepLinkNotifier()..setPendingLink(address),
        ),
      ],
    );
    addTearDown(container.dispose);

    await tester.pumpWidget(
      UncontrolledProviderScope(container: container, child: const TSRApp()),
    );

    expect(tester.takeException(), isNull);
    expect(container.read(pendingDeepLinkProvider), address);
  });
}
