import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

/// [report] on its own, with the two child pages its figures open. Each one
/// opened adds its whole address to [pushed].
GoRouter reportRouter(Widget report, List<String> pushed) {
  GoRoute child(String path) => GoRoute(
    path: path,
    builder: (_, state) {
      pushed.add(state.uri.toString());
      return const Scaffold();
    },
  );
  return GoRouter(
    routes: [
      GoRoute(path: '/', builder: (_, _) => report),
      child('/admin/reports/students/:token/:classId'),
      child('/admin/reports/student-matrix/:token/:classId'),
    ],
  );
}
