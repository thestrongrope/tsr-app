import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/version/store_links.dart';
import 'package:the_strong_rope/features/home/presentation/widgets/store_links_card.dart';
import 'package:the_strong_rope/features/search/providers/search_provider.dart';

// The web build offers the Android and iOS apps; the addresses come from
// GET /app-version, so the card shows only what the server published.

const _play = 'https://play.google.com/store/apps/details?id=example.invalid';
const _store = 'https://apps.apple.com/app/example-invalid/id1';

Map<String, dynamic> _body({String android = _play, String ios = _store}) => {
  'android': {'storeUrl': android},
  'ios': {'storeUrl': ios},
};

Future<void> _pump(
  WidgetTester tester, {
  bool isWeb = true,
  Future<dynamic> Function()? body,
  List<Uri>? opened,
}) async {
  _fetches = 0;
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        isWebBuildProvider.overrideWithValue(isWeb),
        appVersionBodyProvider.overrideWithValue(() async {
          _fetches++;
          return body == null ? _body() : await body();
        }),
        externalLauncherProvider.overrideWithValue((uri) async {
          opened?.add(uri);
          return true;
        }),
      ],
      child: const MaterialApp(home: Scaffold(body: StoreLinksCard())),
    ),
  );
  await tester.pumpAndSettle();
}

int _fetches = 0;

void main() {
  testWidgets('shows both buttons for two valid addresses', (tester) async {
    await _pump(tester);

    expect(find.text('Get the mobile app'), findsOneWidget);
    expect(find.text('Google Play'), findsOneWidget);
    expect(find.text('App Store'), findsOneWidget);
  });

  for (final bad in ['', 'http://play.example.invalid/x', 'not a url']) {
    testWidgets('hides the Android button for "$bad"', (tester) async {
      await _pump(tester, body: () async => _body(android: bad));

      expect(find.text('Google Play'), findsNothing);
      expect(find.text('App Store'), findsOneWidget);
    });
  }

  testWidgets('hides the iOS button when its address is empty', (tester) async {
    await _pump(tester, body: () async => _body(ios: ''));

    expect(find.text('Google Play'), findsOneWidget);
    expect(find.text('App Store'), findsNothing);
  });

  testWidgets('shows nothing when neither address is valid', (tester) async {
    await _pump(
      tester,
      body: () async => _body(android: '', ios: 'ftp://x'),
    );

    expect(find.text('Get the mobile app'), findsNothing);
  });

  testWidgets('shows nothing when the request fails', (tester) async {
    await _pump(tester, body: () async => throw Exception('offline'));

    expect(find.text('Get the mobile app'), findsNothing);
  });

  testWidgets('shows nothing when the body is not a map', (tester) async {
    await _pump(tester, body: () async => ['nope']);

    expect(find.text('Get the mobile app'), findsNothing);
  });

  testWidgets('shows nothing and asks nothing when not on the web', (
    tester,
  ) async {
    await _pump(tester, isWeb: false);

    expect(find.text('Get the mobile app'), findsNothing);
    expect(_fetches, 0);
  });

  testWidgets('is as wide as the Home cards around it', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          isWebBuildProvider.overrideWithValue(true),
          appVersionBodyProvider.overrideWithValue(() async => _body()),
        ],
        // Home lays its cards out in a column that centres them.
        child: const MaterialApp(
          home: Scaffold(body: Column(children: [StoreLinksCard()])),
        ),
      ),
    );
    await tester.pumpAndSettle();

    final screen = tester.getSize(find.byType(Scaffold)).width;
    expect(tester.getSize(find.byType(StoreLinksCard)).width, screen);
  });

  testWidgets('a tap opens that store address', (tester) async {
    final opened = <Uri>[];
    await _pump(tester, opened: opened);

    await tester.tap(find.text('App Store'));
    await tester.pump();
    await tester.tap(find.text('Google Play'));
    await tester.pump();

    expect(opened, [Uri.parse(_store), Uri.parse(_play)]);
  });
}
