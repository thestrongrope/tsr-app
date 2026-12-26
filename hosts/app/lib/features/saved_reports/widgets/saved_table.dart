import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/layout/table_scroll.dart';
import '../../../core/layout/width_class.dart';
import '../../reports/widgets/figure_link.dart';
import '../models/saved_report.dart';

/// Columns and rows: a table on a wide window, otherwise a card for each row
/// headed by its first cell. A figure in a column that opens calls [onOpen]
/// with the row's index. [action] is what a row offers besides its cells: the
/// last column of the table, or under the card's figures.
class SavedTable extends ConsumerWidget {
  const SavedTable({
    super.key,
    required this.columns,
    required this.rows,
    this.onOpen,
    this.action,
  });

  final List<SavedColumn> columns;
  final List<List<Object?>> rows;
  final void Function(int row, SavedColumn column)? onOpen;
  final Widget Function(int row)? action;

  VoidCallback? _open(int row, int column) {
    final open = onOpen;
    if (open == null || !columns[column].opens || rows[row][column] == null) {
      return null;
    }
    return () => open(row, columns[column]);
  }

  Widget _figure(int row, int column, {required bool labelled}) {
    final value = columns[column].format(rows[row][column]);
    final onTap = _open(row, column);
    final link = FigureLink(
      labelled ? '${columns[column].label}: $value' : value,
      onTap: onTap,
    );
    if (onTap == null) return link;
    return Tooltip(
      message: 'Show the rows behind ${columns[column].label}',
      child: link,
    );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) =>
      isWideLayout(context, ref) ? _table() : _cards(context);

  Widget _table() => TableScroll(
    child: DataTable(
      columns: [
        for (final c in columns)
          DataColumn(
            label: Text(c.label),
            numeric:
                c.kind == SavedColumnKind.number ||
                c.kind == SavedColumnKind.percent,
          ),
        if (action != null) const DataColumn(label: Text('Message')),
      ],
      rows: [
        for (var r = 0; r < rows.length; r++)
          DataRow(
            cells: [
              for (var c = 0; c < columns.length; c++)
                DataCell(_figure(r, c, labelled: false)),
              if (action != null) DataCell(action!(r)),
            ],
          ),
      ],
    ),
  );

  Widget _cards(BuildContext context) => CardColumns(
    children: [
      for (var r = 0; r < rows.length; r++)
        Card(
          margin: const EdgeInsets.only(bottom: 8),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                if (columns.isNotEmpty)
                  Text(
                    columns.first.format(rows[r].first),
                    style: Theme.of(context).textTheme.titleSmall?.copyWith(
                      fontWeight: FontWeight.bold,
                    ),
                  ),
                Wrap(
                  spacing: 16,
                  runSpacing: 4,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  children: [
                    for (var c = 1; c < columns.length; c++)
                      _figure(r, c, labelled: true),
                  ],
                ),
                if (action != null) action!(r),
              ],
            ),
          ),
        ),
    ],
  );
}
