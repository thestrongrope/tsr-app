import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/app_router.dart';

// The addresses of the old reports that a saved report replaced (504). Whether
// a member may follow them is in app_router_test.dart.
void main() {
  testWidgets('TC-REP-R58-01 an old report\'s address opens the saved report '
      'that replaced it', (tester) async {
    // The route table alone: the router itself needs Firebase.
    final router = GoRouter(
      navigatorKey: rootNavigatorKey,
      routes: buildRoutes(NavigatorObserver.new),
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(const SizedBox());
    final context = tester.element(find.byType(SizedBox));

    const opens = {
      '/admin/reports/weekly': '/admin/reports/saved/weekly',
      '/admin/reports/summary': '/admin/reports/saved/class-summary',
      '/admin/reports/subject-conduction':
          '/admin/reports/saved/subjects-taught',
      '/admin/reports/mcq-adherence': '/admin/reports/saved/mcq-adherence',
      '/admin/reports/active-teachers': '/admin/reports/saved/active-teachers',
    };
    for (final MapEntry(key: old, value: saved) in opens.entries) {
      final match = router.configuration.findMatch(Uri.parse(old));
      final state = match.last.buildState(router.configuration, match);
      final redirect = match.last.route.redirect;

      expect(redirect?.call(context, state), saved, reason: old);
    }
  });
}
