import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/reading_width.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/widgets/content_width_cap.dart';

// Forms and reading pages keep a comfortable column on a wide window, and are
// unchanged anywhere else (epic 271, LAYOUT-R7).

Future<void> _pump(
  WidgetTester tester, {
  required Size window,
  bool widePlatform = true,
}) async {
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [wideLayoutPlatformProvider.overrideWithValue(widePlatform)],
      child: MaterialApp(
        home: Scaffold(
          body: ReadingWidth(
            child: ListView(children: const [TextField(key: Key('field'))]),
          ),
        ),
      ),
    ),
  );
}

Rect _field(WidgetTester tester) =>
    tester.getRect(find.byKey(const Key('field')));

void main() {
  testWidgets('a wide window holds the content in a centred column', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1920, 1080));

    final field = _field(tester);
    expect(field.width, kMaxContentWidth);
    expect(field.center.dx, 960);
    expect(field.top, 0, reason: 'the column starts at the top');
  });

  testWidgets('a narrow window leaves the content full width', (tester) async {
    await _pump(tester, window: const Size(1199, 800));

    expect(_field(tester).width, 1199);
  });

  testWidgets('a phone or a tablet leaves the content full width', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1366, 1024), widePlatform: false);

    expect(_field(tester).width, 1366);
  });
}
