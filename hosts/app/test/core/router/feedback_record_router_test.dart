import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/route_config.dart';

void main() {
  // TC-FEEDBACK-R50-04: a tab pressed during a save would drop its answer, and
  // a second attempt would then record the request twice.
  test('Record a request lies over the tabs, the review list among them', () {
    final router = GoRouter(
      navigatorKey: rootNavigatorKey,
      routes: buildRoutes(NavigatorObserver.new),
    );
    addTearDown(router.dispose);

    RouteMatchBase topOf(String path) =>
        router.configuration.findMatch(Uri.parse(path)).matches.last;

    expect(topOf(AppRoutes.adminFeedback), isA<ShellRouteMatch>());
    expect(topOf(AppRoutes.adminFeedbackRecord), isA<RouteMatch>());
  });
}
