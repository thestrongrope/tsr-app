import 'event_calendar_models.dart';

/// The Hijri date of [day], counted from one calendar's month [starts], or
/// null when they do not say. A month ends where the next one starts; while
/// the next start is unknown only days 1 to 29 are certain.
HijriDate? hijriDateOf(DateTime day, List<HijriMonthStart> starts) {
  // Counted in UTC: local midnights lose a day at clock changes.
  final date = DateTime.utc(day.year, day.month, day.day);
  HijriMonthStart? latest;
  for (final start in starts) {
    if (start.startsOn.isAfter(date)) continue;
    if (latest == null || start.startsOn.isAfter(latest.startsOn)) {
      latest = start;
    }
  }
  if (latest == null) return null;
  final number = date.difference(latest.startsOn).inDays + 1;
  final last = _nextIsKnown(latest, starts) ? 30 : 29;
  return number > last ? null : HijriDate(latest.year, latest.month, number);
}

bool _nextIsKnown(HijriMonthStart month, List<HijriMonthStart> starts) {
  final year = month.month == 12 ? month.year + 1 : month.year;
  final next = month.month == 12 ? 1 : month.month + 1;
  return starts.any((start) => start.year == year && start.month == next);
}

/// Whether an event's [own] Hijri date is not the one counted for [day], the
/// day it shows on: calendars can differ by a day.
bool hijriDiffers(DateTime day, HijriDate? own, List<HijriMonthStart> starts) {
  final counted = hijriDateOf(day, starts);
  return own != null && counted != null && own != counted;
}
