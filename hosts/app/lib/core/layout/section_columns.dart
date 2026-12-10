import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'width_class.dart';

/// A screen made of different sections (Home, the Library), as groups of
/// sections that belong together.
///
/// A phone, a tablet and a narrow window stack every group in order, as
/// before. A wide window has two equal columns: the first group, and the rest
/// under one another. An extra wide window gives each group its own column
/// (epic 271, LAYOUT-R5).
class SectionColumns extends ConsumerWidget {
  /// The sections, grouped. The first group is the screen's main column.
  final List<List<Widget>> groups;

  const SectionColumns({super.key, required this.groups});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final all = [for (final group in groups) ...group];
    if (!isWideLayout(context, ref) || groups.length < 2) return _column(all);

    final extraWide = WidthClass.ofContext(context) == WidthClass.extraWide;
    final columns = extraWide
        ? groups
        : [
            groups.first,
            [for (final group in groups.skip(1)) ...group],
          ];
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        for (final column in columns) Expanded(child: _column(column)),
      ],
    );
  }

  Widget _column(List<Widget> sections) =>
      Column(mainAxisSize: MainAxisSize.min, children: sections);
}
