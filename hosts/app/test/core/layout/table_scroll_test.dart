import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/table_scroll.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';

// A table uses the width of a wide window, and still scrolls sideways when it
// needs more (epic 271, LAYOUT-R6).

Future<void> _pump(
  WidgetTester tester, {
  required Size window,
  bool widePlatform = true,
  int columns = 2,
}) async {
  tester.view.physicalSize = window;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [wideLayoutPlatformProvider.overrideWithValue(widePlatform)],
      child: MaterialApp(
        home: Scaffold(
          body: TableScroll(
            child: DataTable(
              columns: [
                for (var c = 0; c < columns; c++)
                  DataColumn(label: Text('column $c')),
              ],
              rows: [
                DataRow(
                  cells: [
                    for (var c = 0; c < columns; c++) DataCell(Text('cell $c')),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    ),
  );
}

double _tableWidth(WidgetTester tester) =>
    tester.getSize(find.byType(DataTable)).width;

void main() {
  testWidgets('a wide window stretches a small table across it', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1280, 800));

    expect(_tableWidth(tester), 1280);
    expect(
      tester.getTopLeft(find.text('column 1')).dx,
      greaterThan(500),
      reason: 'the columns share the spare width',
    );
  });

  testWidgets('a narrow window leaves the table at its own width', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1199, 800));

    expect(_tableWidth(tester), lessThan(400));
  });

  testWidgets('a phone or a tablet leaves the table at its own width', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1366, 800), widePlatform: false);

    expect(_tableWidth(tester), lessThan(400));
  });

  testWidgets('a table wider than a wide window still scrolls sideways', (
    tester,
  ) async {
    await _pump(tester, window: const Size(1280, 800), columns: 30);

    expect(_tableWidth(tester), greaterThan(1280));
    expect(find.text('column 29').hitTestable(), findsNothing);
    await tester.drag(
      find.byType(SingleChildScrollView),
      const Offset(-5000, 0),
    );
    await tester.pumpAndSettle();
    expect(find.text('column 29').hitTestable(), findsOneWidget);
  });
}
