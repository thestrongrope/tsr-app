import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/card_columns.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';

// Card lists flow into columns on a wide window (epic 271, LAYOUT-R5).

Future<void> _pump(
  WidgetTester tester, {
  required Size window,
  required bool widePlatform,
  int cards = 5,
}) async {
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [wideLayoutPlatformProvider.overrideWithValue(widePlatform)],
      child: MaterialApp(
        home: Scaffold(
          body: SingleChildScrollView(
            child: CardColumns(
              children: [
                for (var i = 0; i < cards; i++)
                  SizedBox(height: 40, child: Text('card $i')),
              ],
            ),
          ),
        ),
      ),
    ),
  );
}

/// How many cards share the first card's row.
int _columns(WidgetTester tester, int cards) {
  final top = tester.getTopLeft(find.text('card 0')).dy;
  var count = 0;
  for (var i = 0; i < cards; i++) {
    if (tester.getTopLeft(find.text('card $i')).dy == top) count++;
  }
  return count;
}

void main() {
  test('columns are at least 400 wide, from one to four', () {
    expect(cardColumnsFor(399), 1);
    expect(cardColumnsFor(799), 1);
    expect(cardColumnsFor(800), 2);
    expect(cardColumnsFor(1250), 3);
    expect(cardColumnsFor(1600), 4);
    expect(cardColumnsFor(3000), 4);
  });

  testWidgets('a wide window lays the cards in columns, left to right', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1280, 800), widePlatform: true);

    expect(_columns(tester, 5), 3);
    final first = tester.getTopLeft(find.text('card 0'));
    final second = tester.getTopLeft(find.text('card 1'));
    final fourth = tester.getTopLeft(find.text('card 3'));
    expect(second.dx, greaterThan(first.dx));
    expect(fourth.dx, first.dx);
    expect(fourth.dy, greaterThan(first.dy));
  });

  testWidgets('a narrow window keeps one column', (tester) async {
    await _pump(tester, window: const Size(1199, 800), widePlatform: true);

    expect(_columns(tester, 5), 1);
  });

  testWidgets('a phone or a tablet keeps one column at any width', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1366, 1024), widePlatform: false);

    expect(_columns(tester, 5), 1);
  });

  testWidgets('a last row with fewer cards keeps the column width', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1280, 800), widePlatform: true);

    final firstWidth = tester.getSize(find.text('card 0')).width;
    final lastWidth = tester.getSize(find.text('card 4')).width;
    expect(lastWidth, firstWidth);
  });

  testWidgets('no cards lays out nothing', (tester) async {
    await _pump(
      tester,
      window: const Size(1280, 800),
      widePlatform: true,
      cards: 0,
    );

    expect(tester.takeException(), isNull);
  });
}
