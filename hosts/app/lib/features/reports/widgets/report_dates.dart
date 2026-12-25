import 'package:flutter/material.dart';

String _isoDay(DateTime d) =>
    '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// Asks for a period, starting on [from] to [to] (`YYYY-MM-DD`) when they name
/// one; the days chosen, in the same form, or null.
Future<({String from, String to})?> pickReportDates(
  BuildContext context,
  String? from,
  String? to,
) async {
  final start = DateTime.tryParse(from ?? '');
  final end = DateTime.tryParse(to ?? '');
  final today = DateUtils.dateOnly(DateTime.now());
  final shown = start != null && end != null && !end.isBefore(start)
      ? DateTimeRange(start: start, end: end)
      : null;
  // The picker refuses a range outside its limits; the server's days and a
  // typed address can both fall outside the usual ones.
  var first = DateTime(2021, 11);
  var last = today;
  if (shown != null && shown.start.isBefore(first)) first = shown.start;
  if (shown != null && shown.end.isAfter(last)) last = shown.end;
  final range = await showDateRangePicker(
    context: context,
    firstDate: first,
    lastDate: last,
    initialDateRange: shown,
  );
  if (range == null) return null;
  return (from: _isoDay(range.start), to: _isoDay(range.end));
}
