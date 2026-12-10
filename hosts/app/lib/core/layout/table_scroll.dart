import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'width_class.dart';

/// A table that scrolls sideways when it is wider than its place.
///
/// While the wide layout is on, the table is also made at least as wide as
/// its place, so a table with few columns spans a wide window instead of
/// sitting at its left (epic 271, LAYOUT-R6). Anywhere else it keeps its own
/// width, as on a phone.
class TableScroll extends ConsumerWidget {
  /// The table, usually a `DataTable`.
  final Widget child;

  /// A key for the scrolling part, for a test to find it.
  final Key? scrollKey;

  const TableScroll({super.key, required this.child, this.scrollKey});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (!isWideLayout(context, ref)) return _scroll(child);

    return LayoutBuilder(
      builder: (context, constraints) => _scroll(
        ConstrainedBox(
          constraints: BoxConstraints(minWidth: constraints.maxWidth),
          child: child,
        ),
      ),
    );
  }

  Widget _scroll(Widget table) => SingleChildScrollView(
    key: scrollKey,
    scrollDirection: Axis.horizontal,
    child: table,
  );
}
