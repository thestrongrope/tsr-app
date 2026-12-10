import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/widgets/content_width_cap.dart';

// Shared by the form and reading-page tests (epic 271, LAYOUT-R7): where one
// piece of a body sits in a 1920 pixel window.

/// [content] sits in the centred column: no wider than [kMaxContentWidth],
/// and centred in the window.
void expectInCentredColumn(WidgetTester tester, Finder content) {
  final rect = tester.getRect(content.first);
  expect(rect.width, lessThanOrEqualTo(kMaxContentWidth));
  expect(rect.center.dx, closeTo(960, 1));
}

/// [content] is wider than the column: the window is not capped.
void expectWiderThanColumn(WidgetTester tester, Finder content) {
  expect(tester.getRect(content.first).width, greaterThan(kMaxContentWidth));
}
