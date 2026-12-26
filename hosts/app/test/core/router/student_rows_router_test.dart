import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/core/services/app_analytics.dart';

// The two pages of one student's rows (416): each is a child of its report.
void main() {
  for (final (path, name) in const [
    (
      '/admin/reports/students/900101/12?from=2026-11-01&show=present',
      RouteNames.adminStudentRows,
    ),
    (
      '/admin/reports/student-matrix/900101/12?show=held',
      RouteNames.adminStudentMatrixRows,
    ),
  ]) {
    test('$path is a page under its report', () {
      // The route table alone: the router itself needs Firebase.
      final router = GoRouter(
        navigatorKey: rootNavigatorKey,
        routes: buildRoutes(NavigatorObserver.new),
      );
      addTearDown(router.dispose);

      final match = router.configuration.findMatch(Uri.parse(path));

      expect(match.last.route.name, name);
      expect(match.fullPath, '${path.split('/900101').first}/:token/:classId');
      expect(match.pathParameters, {'token': '900101', 'classId': '12'});
    });
  }

  test('opening one is counted as opening its report', () {
    expect(analyticsEventForRoute(RouteNames.adminStudentRows)?.$2, {
      'report': 'student_performance',
    });
    expect(analyticsEventForRoute(RouteNames.adminStudentMatrixRows)?.$2, {
      'report': 'student_matrix',
    });
  });
}
