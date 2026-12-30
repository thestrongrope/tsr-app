import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/widgets/app_scroll_behavior.dart';
import 'package:the_strong_rope/core/widgets/content_width_cap.dart';

import '../../support/content_width.dart';

void main() {
  for (final width in [600.0, 840.0, 1200.0]) {
    testWidgets('content fills up to 840 dp in a $width dp window', (
      tester,
    ) async {
      setWindow(tester, Size(width, 800));
      const contentKey = Key('content');
      await tester.pumpWidget(
        const MaterialApp(
          home: Scaffold(
            body: ContentWidthCap(
              child: SizedBox(
                key: contentKey,
                width: double.infinity,
                height: 100,
              ),
            ),
          ),
        ),
      );

      final rect = tester.getRect(find.byKey(contentKey));
      expect(rect.width, width > 840 ? 840 : width);
      expect(rect.center.dx, width / 2);
      expect(rect.top, 0);
      expect(tester.takeException(), isNull);
    });
  }

  group('a scrolling page in a wide window (issue 592)', () {
    final macOS = TargetPlatformVariant.only(TargetPlatform.macOS);
    const listKey = Key('list');

    Widget list({int rows = 60, Key key = listKey, int noteAt = -1}) =>
        ListView.builder(
          key: key,
          itemExtent: 50,
          itemCount: rows,
          itemBuilder: (_, i) => i == noteAt
              ? TextField(
                  maxLines: 2,
                  controller: TextEditingController(text: 'line\n' * 20),
                )
              : Text('row $i'),
        );

    Future<void> pump(WidgetTester tester, Widget body) async {
      setWindow(tester, const Size(1600, 800));
      await tester.pumpWidget(
        MaterialApp(
          scrollBehavior: const AppScrollBehavior(),
          home: Scaffold(body: ContentWidthCap(child: body)),
        ),
      );
      await tester.pump();
    }

    double offset(WidgetTester tester, [Key key = listKey]) => tester
        .state<ScrollableState>(
          find
              .descendant(
                of: find.byKey(key),
                matching: find.byType(Scrollable),
              )
              .first,
        )
        .position
        .pixels;

    Future<void> wheel(
      WidgetTester tester,
      Offset at, [
      double dy = 120,
    ]) async {
      final mouse = TestPointer(1, PointerDeviceKind.mouse)..hover(at);
      await tester.sendEventToBinding(mouse.scroll(Offset(0, dy)));
      await tester.pumpAndSettle();
    }

    testWidgets('the wheel scrolls it over either margin', (tester) async {
      await pump(tester, list());

      await wheel(tester, const Offset(40, 400));
      expect(offset(tester), 120);
      await wheel(tester, const Offset(1500, 400));
      expect(offset(tester), 240);
    }, variant: macOS);

    testWidgets('the wheel over the content scrolls it once', (tester) async {
      await pump(tester, list());

      await wheel(tester, const Offset(800, 400));
      expect(offset(tester), 120);
    }, variant: macOS);

    testWidgets('the wheel stops at the end and a short page stays', (
      tester,
    ) async {
      await pump(tester, list());
      await wheel(tester, const Offset(40, 400), 100000);
      expect(offset(tester), 60 * 50 - 800);

      await pump(tester, list(rows: 3));
      await wheel(tester, const Offset(40, 400));
      expect(offset(tester), 0);
      expect(tester.takeException(), isNull);
    }, variant: macOS);

    testWidgets('its one scrollbar is at the window edge and drags', (
      tester,
    ) async {
      await pump(tester, list());

      expect(find.byType(Scrollbar), findsOneWidget);
      expect(tester.getRect(find.byType(Scrollbar)).right, 1600);
      // Shows the bar, then takes its thumb.
      await wheel(tester, const Offset(1500, 400), 1);
      final drag = await tester.startGesture(
        const Offset(1597, 20),
        kind: PointerDeviceKind.mouse,
      );
      await tester.pump();
      await drag.moveBy(const Offset(0, 100));
      await drag.up();
      await tester.pumpAndSettle();
      expect(offset(tester), greaterThan(200));
    }, variant: macOS);

    testWidgets('a list that replaces another is the one that scrolls', (
      tester,
    ) async {
      await pump(tester, list(key: const Key('first')));
      await pump(tester, list(key: const Key('second')));

      await wheel(tester, const Offset(40, 400));
      expect(offset(tester, const Key('second')), 120);
      await pump(tester, const Text('no list'));
      await wheel(tester, const Offset(40, 400));
      expect(tester.takeException(), isNull);
    }, variant: macOS);

    testWidgets('a scrolling field inside the page keeps its own bar', (
      tester,
    ) async {
      await pump(tester, list(noteAt: 1));

      expect(find.byType(Scrollbar), findsNWidgets(2));
      await wheel(tester, const Offset(40, 400));
      expect(offset(tester), 120, reason: 'the page scrolls, not the field');
    }, variant: macOS);

    testWidgets('a phone or a tablet shows no bar', (tester) async {
      await pump(tester, list());
      expect(find.byType(Scrollbar), findsNothing);
    }, variant: TargetPlatformVariant.mobile());
  });
}
