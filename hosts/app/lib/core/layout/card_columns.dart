import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'width_class.dart';

/// The narrowest a card gets when a list of cards flows into columns.
const double kMinCardWidth = 400;

/// The most columns a list of cards flows into, however wide the window.
const int kMaxCardColumns = 4;

/// The space between two columns of cards.
const double kCardColumnGap = 12;

/// How many columns of cards fit in [width]: each at least [kMinCardWidth]
/// wide, from one to [kMaxCardColumns]. The one place this is decided
/// (epic 271, LAYOUT-R5).
int cardColumnsFor(double width) {
  final fit = (width / kMinCardWidth).floor();
  return fit.clamp(1, kMaxCardColumns);
}

/// A group of same-kind cards. While the wide layout is on (the web or a
/// desktop app, in a wide window) the cards flow into equal columns, read left
/// to right and then down; otherwise they are one column, as on a phone.
///
/// The cards keep their own bottom margin, so rows need no gap of their own.
/// Cards in one row are as tall as the tallest of them.
class CardColumns extends ConsumerWidget {
  final List<Widget> children;

  const CardColumns({super.key, required this.children});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (!isWideLayout(context, ref)) return _column(children);

    return LayoutBuilder(
      builder: (context, constraints) {
        final columns = cardColumnsFor(constraints.maxWidth);
        if (columns == 1) return _column(children);
        return _column([
          for (var start = 0; start < children.length; start += columns)
            _row(start, columns),
        ]);
      },
    );
  }

  Widget _column(List<Widget> widgets) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    mainAxisSize: MainAxisSize.min,
    children: widgets,
  );

  /// One row of [columns] cards from [start]; a short last row is filled with
  /// empty places so its cards keep the column width.
  Widget _row(int start, int columns) {
    final cells = <Widget>[];
    for (var column = 0; column < columns; column++) {
      if (column > 0) cells.add(const SizedBox(width: kCardColumnGap));
      final index = start + column;
      cells.add(
        Expanded(
          child: index < children.length
              ? children[index]
              : const SizedBox.shrink(),
        ),
      );
    }
    return IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: cells,
      ),
    );
  }
}
