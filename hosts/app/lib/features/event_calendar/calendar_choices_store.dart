import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:hive_ce/hive.dart';

import '../../core/constants/app_constants.dart';
import 'event_calendar_models.dart';

/// The member's moon-sighting correction of one Hijri month of one calendar:
/// [days] is -1 or 1, and 0 means "as printed".
class MonthShift {
  const MonthShift(this.calendar, this.year, this.month, this.days);

  final String calendar;
  final int year;
  final int month;
  final int days;

  bool isFor(String calendarId, int hijriYear, int hijriMonth) =>
      calendar == calendarId && year == hijriYear && month == hijriMonth;

  @override
  bool operator ==(Object other) =>
      other is MonthShift &&
      other.isFor(calendar, year, month) &&
      other.days == days;

  @override
  int get hashCode => Object.hash(calendar, year, month, days);
}

/// What a member follows and shifts. It never leaves the device.
class CalendarChoices {
  const CalendarChoices({
    required this.followed,
    required this.main,
    required this.shifts,
  });

  factory CalendarChoices.fromJson(Map<String, Object?> json) =>
      CalendarChoices(
        followed: List<String>.from(json['followed'] as List),
        main: json['main'] as String?,
        shifts: [
          for (final item in json['shifts'] as List)
            _shiftFromJson(Map<String, Object?>.from(item as Map)),
        ],
      );

  static MonthShift _shiftFromJson(Map<String, Object?> json) {
    final days = json['days'] as int;
    if (days != -1 && days != 1) throw FormatException('Shift of $days days');
    return MonthShift(
      json['calendar'] as String,
      json['year'] as int,
      json['month'] as int,
      days,
    );
  }

  final List<String> followed;

  /// The calendar the Hijri date comes from.
  final String? main;
  final List<MonthShift> shifts;

  Map<String, Object?> toJson() => {
    'followed': followed,
    'main': main,
    'shifts': [
      for (final shift in shifts)
        {
          'calendar': shift.calendar,
          'year': shift.year,
          'month': shift.month,
          'days': shift.days,
        },
    ],
  };
}

/// What applies now: [saved] held against the offered [calendars], or the
/// list's own defaults when the member follows none of them. `followed` is in
/// the published order and `main` is a followed printed calendar, or null.
CalendarChoices resolveChoices(
  List<OfferedCalendar> calendars,
  CalendarChoices? saved,
) {
  var followed = [
    for (final calendar in calendars)
      if (saved?.followed.contains(calendar.id) ?? false) calendar,
  ];
  if (followed.isEmpty) {
    followed = calendars.where((c) => c.followedByDefault).toList();
  }
  final printed = [
    for (final calendar in followed)
      if (calendar.kind == CalendarKind.printed) calendar.id,
  ];
  return CalendarChoices(
    followed: [for (final calendar in followed) calendar.id],
    main: printed.contains(saved?.main) ? saved?.main : printed.firstOrNull,
    shifts: saved?.shifts ?? const [],
  );
}

/// The document to save after following or unfollowing [id]. Ids that are no
/// longer offered stay in it.
CalendarChoices withFollowed(
  List<OfferedCalendar> calendars,
  CalendarChoices? saved,
  String id, {
  required bool on,
}) {
  final offered = {for (final calendar in calendars) calendar.id};
  if (!offered.contains(id)) throw ArgumentError.value(id, 'id', 'Not offered');
  final base = _toChange(calendars, saved);
  final wanted = {...base.followed.where(offered.contains)};
  on ? wanted.add(id) : wanted.remove(id);
  if (wanted.isEmpty) throw StateError('One calendar must stay followed');
  return CalendarChoices(
    followed: [
      ...offered.where(wanted.contains),
      ...base.followed.where((old) => !offered.contains(old)),
    ],
    main: base.main,
    shifts: base.shifts,
  );
}

/// The document to save after choosing [id] as the main calendar.
CalendarChoices withMain(
  List<OfferedCalendar> calendars,
  CalendarChoices? saved,
  String id,
) {
  _requireFollowedPrinted(calendars, saved, id);
  final base = _toChange(calendars, saved);
  return CalendarChoices(
    followed: base.followed,
    main: id,
    shifts: base.shifts,
  );
}

/// The document to save after moving a month; a shift of 0 days undoes it.
CalendarChoices withShift(
  List<OfferedCalendar> calendars,
  CalendarChoices? saved,
  MonthShift shift,
) {
  _requireFollowedPrinted(calendars, saved, shift.calendar);
  if (shift.days < -1 || shift.days > 1) {
    throw ArgumentError.value(shift.days, 'days', 'One day at most');
  }
  final base = _toChange(calendars, saved);
  return CalendarChoices(
    followed: base.followed,
    main: base.main,
    shifts: [
      for (final old in base.shifts)
        if (!old.isFor(shift.calendar, shift.year, shift.month)) old,
      if (shift.days != 0) shift,
    ],
  );
}

/// The document a change starts from: [saved] as it is while the member follows
/// a calendar that is still offered. Otherwise the default applies, and the
/// change saves its `followed` and `main`, so that a later change of the default
/// does not reach this member. Ids no longer offered stay.
CalendarChoices _toChange(
  List<OfferedCalendar> calendars,
  CalendarChoices? saved,
) {
  final chose =
      saved != null && calendars.any((c) => saved.followed.contains(c.id));
  if (chose) return saved;
  final current = resolveChoices(calendars, saved);
  return CalendarChoices(
    followed: [...current.followed, ...?saved?.followed],
    main: current.main,
    shifts: current.shifts,
  );
}

void _requireFollowedPrinted(
  List<OfferedCalendar> calendars,
  CalendarChoices? saved,
  String id,
) {
  final followed = resolveChoices(calendars, saved).followed;
  final printed = calendars.any(
    (c) => c.id == id && c.kind == CalendarKind.printed,
  );
  if (!printed || !followed.contains(id)) {
    throw ArgumentError.value(id, 'id', 'Not a followed printed calendar');
  }
}

/// One document per member on this device, in the settings box under
/// `calendar_choices:<token>`. It is kept across sign-out and removed only when
/// the member's account is deleted.
class CalendarChoicesStore {
  CalendarChoicesStore(this.owner, [Box<dynamic>? box]) : _box = box;

  final int owner;
  final Box<dynamic>? _box;

  Box<dynamic> get _settings =>
      _box ?? Hive.box<dynamic>(AppConstants.settingsBoxKey);

  String get _key => 'calendar_choices:$owner';

  /// Null when nothing is saved, or what is saved cannot be read.
  CalendarChoices? read() {
    try {
      final stored = _settings.get(_key);
      if (stored == null) return null;
      return CalendarChoices.fromJson(
        Map<String, Object?>.from(jsonDecode(stored as String) as Map),
      );
    } catch (e) {
      debugPrint('🟡 Failed to read calendar choices: $e');
      return null;
    }
  }

  Future<void> save(CalendarChoices choices) =>
      _settings.put(_key, jsonEncode(choices.toJson()));

  Future<void> delete() => _settings.delete(_key);
}
