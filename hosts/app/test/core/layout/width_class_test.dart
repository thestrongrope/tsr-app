import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';

// The one definition of the app's width classes (epic 271, LAYOUT-R4).
void main() {
  test('a width falls in the class its range names', () {
    expect(WidthClass.of(375), WidthClass.compact);
    expect(WidthClass.of(599), WidthClass.compact);
    expect(WidthClass.of(600), WidthClass.medium);
    expect(WidthClass.of(1199), WidthClass.medium);
    expect(WidthClass.of(1200), WidthClass.wide);
    expect(WidthClass.of(1799), WidthClass.wide);
    expect(WidthClass.of(1800), WidthClass.extraWide);
    expect(WidthClass.of(2560), WidthClass.extraWide);
  });

  test('wide and extra wide are the wide classes', () {
    expect(WidthClass.compact.isWide, isFalse);
    expect(WidthClass.medium.isWide, isFalse);
    expect(WidthClass.wide.isWide, isTrue);
    expect(WidthClass.extraWide.isWide, isTrue);
  });
}
