import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/route_config.dart';

void main() {
  test('the runs of an entry are a page under My queries (621)', () {
    // The route table alone: the router itself needs Firebase.
    final router = GoRouter(
      navigatorKey: rootNavigatorKey,
      routes: buildRoutes(NavigatorObserver.new),
    );
    addTearDown(router.dispose);

    final match = router.configuration.findMatch(
      Uri.parse(AppRoutes.adminReportRunsPath('made-7')),
    );

    expect(match.last.route.name, RouteNames.adminReportRuns);
    expect(match.pathParameters, {'key': 'made-7'});
  });
}
