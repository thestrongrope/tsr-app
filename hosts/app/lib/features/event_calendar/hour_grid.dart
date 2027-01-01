import 'dart:async';
import 'dart:math';

import 'package:flutter/material.dart';
import 'package:flutter/semantics.dart';
import 'package:intl/intl.dart';

import '../../core/theme/app_theme.dart';
import 'calendar_view_data.dart';

/// Something with a time and a length on one day, in the phone's time.
typedef TimedEntry = ({
  Key key,
  DateTime start,
  Duration length,
  String title,
  EntryLook look,
  VoidCallback onTap,
});

/// An entry's column among the [columns] that share its time.
typedef _Placed = ({TimedEntry entry, int column, int columns});

const _hourHeight = 64.0;
const _gutterWidth = 48.0;

/// The part of the screen's height the hours take at most.
const _screenShare = 0.6;

int _minuteOfDay(DateTime time) => time.hour * 60 + time.minute;

int _startOf(TimedEntry entry) => _minuteOfDay(entry.start);

int _endOf(TimedEntry entry) => _startOf(entry) + entry.length.inMinutes;

/// In order of time. Entries that overlap, directly or through others, share
/// the width in as many columns as are needed at once.
List<_Placed> _sideBySide(List<TimedEntry> entries) {
  final sorted = [...entries]
    ..sort((a, b) {
      final byStart = _startOf(a).compareTo(_startOf(b));
      return byStart != 0 ? byStart : a.title.compareTo(b.title);
    });
  final placed = <_Placed>[];
  final run = <(TimedEntry, int)>[];
  final ends = <int>[];
  void close() {
    for (final (entry, column) in run) {
      placed.add((entry: entry, column: column, columns: ends.length));
    }
    run.clear();
    ends.clear();
  }

  for (final entry in sorted) {
    if (ends.every((end) => end <= _startOf(entry))) close();
    var column = ends.indexWhere((end) => end <= _startOf(entry));
    if (column < 0) {
      column = ends.length;
      ends.add(0);
    }
    ends[column] = _endOf(entry);
    run.add((entry, column));
  }
  close();
  return placed;
}

/// One day hour by hour: 6:00 to midnight, wider when an entry or the present
/// time lies outside. It scrolls by itself and opens at the first entry, or at
/// now on a today with none.
class HourGrid extends StatefulWidget {
  const HourGrid({
    super.key,
    required this.day,
    required this.clock,
    required this.entries,
  });

  /// A plain date, as the calendar holds dates.
  final DateTime day;
  final DateTime Function() clock;
  final List<TimedEntry> entries;

  @override
  State<HourGrid> createState() => _HourGridState();
}

class _HourGridState extends State<HourGrid> {
  late final Timer _minutes;
  ScrollController? _scroll;

  @override
  void initState() {
    super.initState();
    // The line of the present time moves.
    _minutes = Timer.periodic(
      const Duration(minutes: 1),
      (_) => setState(() {}),
    );
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _scroll ??= ScrollController(
      initialScrollOffset: _openingOffset(),
      // Each day opens at its own place, not where another was left.
      keepScrollOffset: false,
    );
  }

  @override
  void dispose() {
    _minutes.cancel();
    _scroll?.dispose();
    super.dispose();
  }

  /// The present minute of the day shown; null on another day.
  int? _now() {
    final now = widget.clock();
    return plainDay(now) == widget.day ? _minuteOfDay(now) : null;
  }

  /// The first and last minute of the grid, on whole hours.
  (int, int) _range() {
    final now = _now();
    final from = [for (final e in widget.entries) _startOf(e), ?now];
    final to = [for (final e in widget.entries) _endOf(e), ?now];
    final first = from.fold(6 * 60, min);
    final last = to.fold(24 * 60, max);
    return (first - first % 60, last + (60 - last % 60) % 60);
  }

  double get _perMinute =>
      MediaQuery.textScalerOf(context).scale(_hourHeight) / 60;

  double get _height {
    final (first, last) = _range();
    return (last - first) * _perMinute;
  }

  double get _viewport =>
      min(_height, MediaQuery.sizeOf(context).height * _screenShare);

  double _openingOffset() {
    final starts = widget.entries.map(_startOf);
    final (first, _) = _range();
    final target = starts.isEmpty ? _now() ?? first : starts.reduce(min);
    return min((target - first) * _perMinute, _height - _viewport);
  }

  @override
  Widget build(BuildContext context) => SizedBox(
    height: _viewport,
    child: SingleChildScrollView(
      controller: _scroll,
      physics: const ClampingScrollPhysics(),
      child: SizedBox(
        height: _height,
        child: LayoutBuilder(
          builder: (context, constraints) => _grid(constraints.maxWidth),
        ),
      ),
    ),
  );

  Widget _grid(double width) {
    final (first, last) = _range();
    final gutter = MediaQuery.textScalerOf(context).scale(_gutterWidth);
    final now = _now();
    return Semantics(
      container: true,
      explicitChildNodes: true,
      child: Stack(
        children: [
          for (var minute = first; minute < last; minute += 60)
            ..._hour(minute, (minute - first) * _perMinute, gutter),
          for (final (order, placed) in _sideBySide(widget.entries).indexed)
            _block(placed, order, first, gutter, width - gutter),
          if (now != null)
            Positioned(
              key: const ValueKey('event_calendar_now'),
              top: (now - first) * _perMinute - 1,
              left: gutter,
              right: 0,
              height: 2,
              child: const IgnorePointer(
                child: ColoredBox(color: AppTheme.errorRed),
              ),
            ),
        ],
      ),
    );
  }

  /// An hour's line and its time.
  List<Widget> _hour(int minute, double top, double gutter) => [
    Positioned(
      top: top,
      left: gutter,
      right: 0,
      height: 1,
      child: const ColoredBox(color: AppTheme.dividerColor),
    ),
    Positioned(
      top: top,
      left: 0,
      width: gutter,
      child: ExcludeSemantics(
        child: Text(
          DateFormat('h a').format(DateTime(2000, 1, 1, 0, minute)),
          style: Theme.of(context).textTheme.labelSmall,
        ),
      ),
    ),
  ];

  Widget _block(
    _Placed placed,
    int order,
    int first,
    double gutter,
    double lanes,
  ) {
    final (:entry, :column, :columns) = placed;
    final textTheme = Theme.of(context).textTheme;
    final time = DateFormat('h:mm a');
    return Positioned(
      top: (_startOf(entry) - first) * _perMinute,
      left: gutter + column * lanes / columns,
      width: lanes / columns - AppTheme.spacingXS / 2,
      height: entry.length.inMinutes * _perMinute,
      child: Semantics(
        key: entry.key,
        container: true,
        button: true,
        sortKey: OrdinalSortKey(order.toDouble()),
        label:
            '${entry.look.label}: ${entry.title}, '
            '${time.format(entry.start)} to '
            '${time.format(entry.start.add(entry.length))}',
        onTap: entry.onTap,
        excludeSemantics: true,
        child: Material(
          color: AppTheme.cardBackground,
          clipBehavior: Clip.antiAlias,
          shape: RoundedRectangleBorder(
            side: BorderSide(color: entry.look.color),
            borderRadius: BorderRadius.circular(AppTheme.radiusXS),
          ),
          child: InkWell(
            onTap: entry.onTap,
            child: Padding(
              padding: const EdgeInsets.all(AppTheme.spacingXS),
              child: Text.rich(
                TextSpan(
                  children: [
                    WidgetSpan(
                      child: Icon(
                        entry.look.icon,
                        size: 16,
                        color: entry.look.color,
                      ),
                    ),
                    TextSpan(
                      text: ' ${entry.title}',
                      style: titleStyle(entry.look, textTheme.titleSmall),
                    ),
                    TextSpan(
                      text: '\n${entry.look.label}',
                      style: textTheme.labelSmall?.copyWith(
                        color: entry.look.color,
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
