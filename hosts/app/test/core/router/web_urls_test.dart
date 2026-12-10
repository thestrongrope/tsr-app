import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/web_urls.dart';

// On the web a pushed screen must show in the address bar, or a reload returns
// the person to the screen underneath (reported 10 Dec 2026). The route tree
// mirrors the app's shape; the real one cannot be built in a test.

GoRouter _router() => GoRouter(
  initialLocation: '/admin',
  routes: [
    GoRoute(
      path: '/admin',
      builder: (_, _) => const Text('admin'),
      routes: [
        GoRoute(path: 'quiz', builder: (_, _) => const Text('quiz admin')),
      ],
    ),
  ],
);

Future<Uri> _addressAfterPush(WidgetTester tester) async {
  final router = _router();
  addTearDown(router.dispose);
  await tester.pumpWidget(MaterialApp.router(routerConfig: router));
  router.push('/admin/quiz');
  await tester.pumpAndSettle();
  expect(find.text('quiz admin'), findsOneWidget);
  return router.routeInformationProvider.value.uri;
}

void main() {
  startAddressTests();

  tearDown(() => GoRouter.optionURLReflectsImperativeAPIs = false);

  testWidgets('on the web a pushed screen is in the address', (tester) async {
    applyRouterOptions(isWeb: true);

    expect((await _addressAfterPush(tester)).path, '/admin/quiz');
  });

  testWidgets('off the web the router keeps its default', (tester) async {
    applyRouterOptions(isWeb: false);

    expect(GoRouter.optionURLReflectsImperativeAPIs, isFalse);
    expect((await _addressAfterPush(tester)).path, '/admin');
  });
}

// The loading screen shown before the router exists resets the browser's
// address to "/", so the address must be read before the app draws anything.
void startAddressTests() {
  test('on the web the address the app started at is kept', () {
    expect(
      startAddress(isWeb: true, defaultRouteName: '/classes/12/dashboard'),
      '/classes/12/dashboard',
    );
  });

  test('the bare site address is not a place to return to', () {
    expect(startAddress(isWeb: true, defaultRouteName: '/'), isNull);
    expect(startAddress(isWeb: true, defaultRouteName: ''), isNull);
  });

  test('a phone start is left to the link handling it already has', () {
    expect(startAddress(isWeb: false, defaultRouteName: '/classes'), isNull);
  });
}
