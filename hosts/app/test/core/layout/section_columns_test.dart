import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/section_columns.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';

// A screen made of different sections (Home, the Library) spreads them over
// columns on a wide window (epic 271, LAYOUT-R5).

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
          body: SingleChildScrollView(
            child: SectionColumns(
              groups: [
                [_section('main one'), _section('main two')],
                [_section('second')],
                [_section('third')],
              ],
            ),
          ),
        ),
      ),
    ),
  );
}

/// A section as wide as its column, as the real ones are.
Widget _section(String name) =>
    Align(alignment: Alignment.topLeft, child: Text(name));

Offset _at(WidgetTester tester, String text) =>
    tester.getTopLeft(find.text(text));

void main() {
  testWidgets('a narrow window stacks every group in order', (tester) async {
    await _pump(tester, window: const Size(1199, 800));

    final tops = [
      for (final t in ['main one', 'main two', 'second', 'third'])
        _at(tester, t).dy,
    ];
    expect(tops, orderedEquals([...tops]..sort()));
    expect(_at(tester, 'third').dx, _at(tester, 'main one').dx);
  });

  testWidgets('a phone or a tablet stacks every group at any width', (
    tester,
  ) async {
    await _pump(tester, window: const Size(2000, 800), widePlatform: false);

    expect(_at(tester, 'second').dx, _at(tester, 'main one').dx);
    expect(_at(tester, 'second').dy, greaterThan(_at(tester, 'main two').dy));
  });

  testWidgets('a wide window has two columns: the first group, then the rest', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1280, 800));

    expect(_at(tester, 'main two').dx, _at(tester, 'main one').dx);
    expect(_at(tester, 'second').dx, greaterThan(_at(tester, 'main one').dx));
    expect(_at(tester, 'second').dy, _at(tester, 'main one').dy);
    expect(_at(tester, 'third').dx, _at(tester, 'second').dx);
    expect(_at(tester, 'third').dy, greaterThan(_at(tester, 'second').dy));
  });

  testWidgets('an extra wide window has a column for each group', (
    tester,
  ) async {
    await _pump(tester, window: const Size(2560, 800));

    expect(_at(tester, 'second').dx, greaterThan(_at(tester, 'main one').dx));
    expect(_at(tester, 'third').dx, greaterThan(_at(tester, 'second').dx));
    expect(_at(tester, 'third').dy, _at(tester, 'main one').dy);
  });
}
