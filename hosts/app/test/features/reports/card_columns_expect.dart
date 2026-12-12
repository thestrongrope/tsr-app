import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';

// Shared by the report screens' tests of the wide layout (epic 271,
// LAYOUT-R6b): a desktop window, and the checks on where two cards sit.

/// A wide desktop window, 1920 by 1080.
void useDesktopWindow(WidgetTester tester) {
  tester.view.physicalSize = const Size(1920, 1080);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
}

/// [first] and [second] are side by side, [first] on the left.
void expectSideBySide(WidgetTester tester, Finder first, Finder second) {
  final a = tester.getTopLeft(first);
  final b = tester.getTopLeft(second);
  expect(b.dy, a.dy);
  expect(b.dx, greaterThan(a.dx));
}

/// [second] is under [first], as in a phone's single column.
void expectStacked(WidgetTester tester, Finder first, Finder second) {
  final a = tester.getTopLeft(first);
  final b = tester.getTopLeft(second);
  expect(b.dy, greaterThan(a.dy));
  expect(b.dx, a.dx);
}
