import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../models/conduction_report.dart' show WeekStatus;
import '../models/weekly_report.dart';

/// How a week's result is shown, on a card and in the grid.
({String label, IconData icon, Color color}) weekCellLook(WeeklyCell cell) =>
    switch (cell.status) {
      WeekStatus.held => (
        label: cell.sessions > 1 ? 'Conducted (${cell.sessions})' : 'Conducted',
        icon: Icons.check,
        color: AppTheme.successGreen,
      ),
      WeekStatus.notHeld => (
        label: 'Not Conducted',
        icon: Icons.close,
        color: AppTheme.errorRed,
      ),
      WeekStatus.notFilled => (
        label: 'Not filled',
        icon: Icons.remove,
        color: AppTheme.warningOrange,
      ),
    };

// Fixed sizes, scaled with the text size: the pinned column and the scrolling
// part are built apart and line up only because neither measures its content.
const double _codeWidth = 112;
const double _levelWidth = 96;
const double _teacherWidth = 176;

// As wide as a month heading ("Dec-2026"), which may stand over one week only.
const double _weekWidth = 76;
const double _headerHeight = 32;
const double _rowHeight = 40;

/// The rows scroll within this share of the window's height (at least eight
/// rows): with the filters above them, the sideways bar then still shows on a
/// 1280 by 800 window. Only the rows in sight are built: 160 classes by 53 weeks is too
/// much to lay out on every letter typed in the search.
const double _rowsShare = 0.5;
const int _fewestRows = 8;

/// Every week of the range for every class, as the web page's wide grid: the
/// headings stay put as the rows scroll, and the class code as level, teacher
/// and the weeks scroll sideways.
/// Not a `DataTable`, which cannot span a heading over columns.
class WeeklyGrid extends StatefulWidget {
  const WeeklyGrid({super.key, required this.weeks, required this.classes});

  final List<WeeklyWeek> weeks;

  /// Each with one cell per entry of [weeks]; a missing one is left blank.
  final List<WeeklyClass> classes;

  @override
  State<WeeklyGrid> createState() => _WeeklyGridState();
}

class _WeeklyGridState extends State<WeeklyGrid> {
  final ScrollController _sideways = ScrollController();

  /// The class codes and the rows beside them, kept at the same offset.
  final ScrollController _codes = ScrollController();
  final ScrollController _rows = ScrollController();

  @override
  void initState() {
    super.initState();
    _codes.addListener(() => _follow(_codes, _rows));
    _rows.addListener(() => _follow(_rows, _codes));
  }

  void _follow(ScrollController leader, ScrollController follower) {
    if (follower.hasClients && follower.offset != leader.offset) {
      follower.jumpTo(leader.offset);
    }
  }

  @override
  void dispose() {
    _sideways.dispose();
    _codes.dispose();
    _rows.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      const _Legend(),
      const SizedBox(height: 8),
      Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          _codeColumn(context),
          // Both bars always shown: a mouse has no other way to see there is
          // more.
          Expanded(
            child: Scrollbar(
              controller: _rows,
              thumbVisibility: true,
              // The rows are inside the sideways scroll view.
              notificationPredicate: (n) => n.depth == 1,
              child: Scrollbar(
                controller: _sideways,
                thumbVisibility: true,
                child: SingleChildScrollView(
                  controller: _sideways,
                  scrollDirection: Axis.horizontal,
                  padding: const EdgeInsets.only(bottom: 12),
                  child: _table(context),
                ),
              ),
            ),
          ),
        ],
      ),
    ],
  );

  /// The class codes, which do not scroll sideways.
  Widget _codeColumn(BuildContext context) => SizedBox(
    width: _scaled(context, _codeWidth),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _box(context, _codeWidth, _headerHeight),
        _lined(_text(context, _codeWidth, _headerHeight, 'Class', bold: true)),
        _lazyRows(
          context,
          _codes,
          (c) =>
              _text(context, _codeWidth, _rowHeight, c.className, bold: true),
        ),
      ],
    ),
  );

  /// The headings and rows of everything beside the codes.
  Widget _table(BuildContext context) => SizedBox(
    width: _scaled(
      context,
      _levelWidth + _teacherWidth + _weekWidth * widget.weeks.length,
    ),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            _box(context, _levelWidth + _teacherWidth, _headerHeight),
            for (final (month, count) in _months(widget.weeks))
              KeyedSubtree(
                key: ValueKey('month-$month'),
                child: _text(
                  context,
                  _weekWidth * count,
                  _headerHeight,
                  month,
                  bold: true,
                ),
              ),
          ],
        ),
        _lined(_columnHeadings(context)),
        _lazyRows(context, _rows, (c) => _classRow(context, c)),
      ],
    ),
  );

  Widget _columnHeadings(BuildContext context) => Row(
    children: [
      _text(context, _levelWidth, _headerHeight, 'Level', bold: true),
      _text(context, _teacherWidth, _headerHeight, 'Teacher', bold: true),
      for (final week in widget.weeks)
        _box(
          context,
          _weekWidth,
          _headerHeight,
          Tooltip(
            message: '${week.from} to ${week.to}',
            child: Center(child: Text(week.label, style: _bold(context))),
          ),
        ),
    ],
  );

  Widget _classRow(BuildContext context, WeeklyClass c) => Row(
    children: [
      _text(context, _levelWidth, _rowHeight, c.level),
      _text(context, _teacherWidth, _rowHeight, c.teacher),
      for (var i = 0; i < widget.weeks.length; i++)
        _box(
          context,
          _weekWidth,
          _rowHeight,
          _Cell(
            key: ValueKey('${c.classId}-$i'),
            cell: i < c.weeks.length ? c.weeks[i] : null,
            place:
                '${c.className}, ${widget.weeks[i].month} '
                '${widget.weeks[i].label}',
          ),
        ),
    ],
  );

  /// One line for each class, built as it comes into sight.
  Widget _lazyRows(
    BuildContext context,
    ScrollController controller,
    Widget Function(WeeklyClass) row,
  ) {
    final rowHeight = _scaled(context, _rowHeight);
    final height = math.min(
      widget.classes.length * rowHeight,
      math.max(
        _fewestRows * rowHeight,
        MediaQuery.sizeOf(context).height * _rowsShare,
      ),
    );
    return SizedBox(
      height: height,
      child: ScrollConfiguration(
        // The one bar for both lists is at the window's edge.
        behavior: ScrollConfiguration.of(context).copyWith(scrollbars: false),
        child: ListView.builder(
          controller: controller,
          // No bounce: the two lists must never part.
          physics: const ClampingScrollPhysics(),
          padding: EdgeInsets.zero,
          itemExtent: rowHeight,
          itemCount: widget.classes.length,
          itemBuilder: (_, index) => _lined(row(widget.classes[index])),
        ),
      ),
    );
  }
}

double _scaled(BuildContext context, double size) =>
    MediaQuery.textScalerOf(context).scale(size);

TextStyle? _bold(BuildContext context) => Theme.of(
  context,
).textTheme.bodySmall?.copyWith(fontWeight: FontWeight.bold);

/// A place of a fixed size, scaled with the text.
Widget _box(
  BuildContext context,
  double width,
  double height, [
  Widget? child,
]) => SizedBox(
  width: _scaled(context, width),
  height: _scaled(context, height),
  child: child,
);

/// One line of text in a [_box], cut with an ellipsis when too long.
Widget _text(
  BuildContext context,
  double width,
  double height,
  String value, {
  bool bold = false,
}) => _box(
  context,
  width,
  height,
  Padding(
    padding: const EdgeInsets.symmetric(horizontal: 8),
    child: Align(
      alignment: Alignment.centerLeft,
      child: Text(
        value,
        maxLines: 1,
        overflow: TextOverflow.ellipsis,
        style: bold ? _bold(context) : null,
      ),
    ),
  ),
);

/// [row] with a line under it.
Widget _lined(Widget row) => DecoratedBox(
  decoration: const BoxDecoration(
    border: Border(bottom: BorderSide(color: AppTheme.dividerColor)),
  ),
  child: row,
);

/// The months of [weeks] in order, each with its number of weeks.
List<(String, int)> _months(List<WeeklyWeek> weeks) {
  final months = <(String, int)>[];
  for (final week in weeks) {
    if (months.isNotEmpty && months.last.$1 == week.month) {
      months.last = (week.month, months.last.$2 + 1);
    } else {
      months.add((week.month, 1));
    }
  }
  return months;
}

/// One class in one week: an icon, the count when held more than once, and the
/// words for a screen reader.
class _Cell extends StatelessWidget {
  const _Cell({super.key, required this.cell, required this.place});

  final WeeklyCell? cell;

  /// The class and week, for a screen reader, which does not see the headings.
  final String place;

  @override
  Widget build(BuildContext context) {
    final cell = this.cell;
    if (cell == null) return const SizedBox.shrink();
    final look = weekCellLook(cell);

    return Semantics(
      container: true,
      label: '$place: ${look.label}',
      excludeSemantics: true,
      child: Row(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Icon(look.icon, size: 18, color: look.color),
          if (cell.status == WeekStatus.held && cell.sessions > 1)
            Text(
              '${cell.sessions}',
              style: TextStyle(color: look.color, fontWeight: FontWeight.bold),
            ),
        ],
      ),
    );
  }
}

/// What the three icons mean.
class _Legend extends StatelessWidget {
  const _Legend();

  @override
  Widget build(BuildContext context) => Wrap(
    spacing: 16,
    children: [
      for (final status in WeekStatus.values)
        _entry(weekCellLook(WeeklyCell(status: status, sessions: 1))),
    ],
  );

  Widget _entry(({String label, IconData icon, Color color}) look) => Row(
    mainAxisSize: MainAxisSize.min,
    children: [
      Icon(look.icon, size: 18, color: look.color),
      const SizedBox(width: 4),
      Text(look.label),
    ],
  );
}
