import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/route_config.dart';

// The class session history with a period and a filter in its address (416).
void main() {
  test('the address a figure builds is the history page', () {
    // The route table alone: the router itself needs Firebase.
    final router = GoRouter(
      navigatorKey: rootNavigatorKey,
      routes: buildRoutes(NavigatorObserver.new),
    );
    addTearDown(router.dispose);

    final address = AppRoutes.classSessionsPath(
      7,
      from: '2026-11-01',
      to: '2026-11-28',
      show: 'not_filled',
    );
    final match = router.configuration.findMatch(Uri.parse(address));

    expect(
      address,
      '/admin/reports/class-sessions/7'
      '?from=2026-11-01&to=2026-11-28&show=not_filled',
    );
    expect(match.last.route.name, RouteNames.adminClassSessionHistory);
    expect(match.pathParameters, {'classId': '7'});
  });
}
