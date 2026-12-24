import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/core/widgets/app_error_view.dart';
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

  testWidgets('a start-up that fails shows the error, also after a link', (
    tester,
  ) async {
    final started = Completer<void>();
    final container = ProviderContainer(
      retry: (_, _) => null,
      overrides: [
        appInitializationProvider.overrideWith((_) => started.future),
      ],
    );
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(container: container, child: const TSRApp()),
    );
    await _openLink(tester, '/classes?from=reminder');

    started.completeError(StateError('no start'));
    await tester.pump();
    await tester.pump();

    expect(find.byType(AppErrorView), findsOneWidget);
    expect(find.byType(CircularProgressIndicator), findsNothing);

    await _openLink(tester, '/join/AB12');
    expect(tester.takeException(), isNull);
    expect(find.byType(AppErrorView, skipOffstage: false), findsOneWidget);
    expect(container.read(pendingDeepLinkProvider), '/join/AB12');
  });

  testWidgets('a link keeps its query', (tester) async {
    final container = ProviderContainer(
      overrides: [
        appInitializationProvider.overrideWith((_) => Completer<void>().future),
      ],
    );
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(container: container, child: const TSRApp()),
    );

    await _openLink(tester, '/guide.php?guide=miqdad');

    expect(container.read(pendingDeepLinkProvider), '/guide.php?guide=miqdad');
  });
}
