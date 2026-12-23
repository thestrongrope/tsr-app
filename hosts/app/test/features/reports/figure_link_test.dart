import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/reports/widgets/figure_link.dart';

Widget _wrap(Widget child) => MaterialApp(
  home: Scaffold(body: Center(child: child)),
);

void main() {
  // FIG-R2, FIG-R7
  testWidgets('without onTap it is plain text with no button semantics', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    await tester.pumpWidget(_wrap(const FigureLink('0 sessions')));

    expect(
      tester.getSemantics(find.text('0 sessions')),
      isNot(isSemantics(isButton: true)),
    );
    expect(
      find.descendant(
        of: find.byType(FigureLink),
        matching: find.byType(InkWell),
      ),
      findsNothing,
    );
    semantics.dispose();
  });

  testWidgets('with onTap it is a button, big enough to tap, and it taps', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    var taps = 0;
    await tester.pumpWidget(
      _wrap(FigureLink('8 sessions', onTap: () => taps++)),
    );

    expect(
      tester.getSemantics(find.text('8 sessions')),
      isSemantics(label: '8 sessions', isButton: true, hasTapAction: true),
    );
    expect(tester.getSize(find.byType(FigureLink)).height, 48);
    await tester.tap(find.text('8 sessions'));
    expect(taps, 1);
    semantics.dispose();
  });
}
