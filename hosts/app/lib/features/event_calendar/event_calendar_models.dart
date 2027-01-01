import '../classes/models/class_schedule.dart';
import '../meetings/models/meeting.dart';

/// What `GET /calendar` answers (`domains/content/spec/api.yaml`). Unknown
/// fields are ignored; a missing or mistyped one throws.
///
/// Every date here is a plain date, held as UTC midnight: it never passes
/// through a time zone, so it is the same day on every phone.
DateTime _plainDate(Object? value) =>
    DateTime.parse('${value as String}T00:00:00Z');

List<T> _list<T>(Object? value, T Function(Map<String, Object?> json) parse) =>
    [
      for (final item in value as List)
        parse(Map<String, Object?>.from(item as Map)),
    ];

class HijriDate {
  const HijriDate(this.year, this.month, this.day);

  factory HijriDate.fromJson(Map<String, Object?> json) =>
      HijriDate(json['year'] as int, json['month'] as int, json['day'] as int);

  final int year;
  final int month;
  final int day;

  @override
  bool operator ==(Object other) =>
      other is HijriDate &&
      other.year == year &&
      other.month == month &&
      other.day == day;

  @override
  int get hashCode => Object.hash(year, month, day);

  @override
  String toString() => '$year-$month-$day';
}

/// The English date on which one calendar says a Hijri month starts.
class HijriMonthStart {
  const HijriMonthStart(this.year, this.month, this.startsOn);

  factory HijriMonthStart.fromJson(Map<String, Object?> json) =>
      HijriMonthStart(
        json['year'] as int,
        json['month'] as int,
        _plainDate(json['startsOn']),
      );

  final int year;
  final int month;
  final DateTime startsOn;
}

/// A kind this build does not know behaves like [tsr].
enum CalendarKind {
  printed,
  tsr;

  factory CalendarKind.fromWire(String wire) =>
      wire == 'printed' ? printed : tsr;
}

/// One calendar a member can follow.
class OfferedCalendar {
  const OfferedCalendar({
    required this.id,
    required this.name,
    required this.kind,
    required this.followedByDefault,
    required this.monthStarts,
  });

  factory OfferedCalendar.fromJson(Map<String, Object?> json) =>
      OfferedCalendar(
        id: json['id'] as String,
        name: json['name'] as String,
        kind: CalendarKind.fromWire(json['kind'] as String),
        followedByDefault: json['followedByDefault'] as bool,
        monthStarts: _list(json['monthStarts'], HijriMonthStart.fromJson),
      );

  final String id;
  final String name;
  final CalendarKind kind;
  final bool followedByDefault;
  final List<HijriMonthStart> monthStarts;
}

/// A kind this build does not know is a plain [event].
enum EventKind {
  occasion,
  quiz,
  event;

  factory EventKind.fromWire(String wire) => switch (wire) {
    'occasion' => occasion,
    'quiz' => quiz,
    _ => event,
  };
}

/// Whether an occasion is one of celebration or of mourning, as TSR confirmed
/// it.
enum EventMark {
  celebration,
  mourning;

  /// Null when TSR has given none, or one this build does not know. Never
  /// guessed from the title.
  static EventMark? fromWire(Object? wire) => switch (wire) {
    'celebration' => celebration,
    'mourning' => mourning,
    _ => null,
  };
}

/// The date one calendar gives for an event.
class EventDate {
  const EventDate(this.calendar, this.date);

  factory EventDate.fromJson(Map<String, Object?> json) =>
      EventDate(json['calendar'] as String, _plainDate(json['date']));

  final String calendar;
  final DateTime date;
}

/// An all-day event of one or more calendars.
class ListedEvent {
  const ListedEvent({
    required this.id,
    required this.title,
    required this.kind,
    required this.hijri,
    required this.dates,
    this.mark,
  });

  factory ListedEvent.fromJson(Map<String, Object?> json) => ListedEvent(
    id: json['id'] as String,
    title: json['title'] as String,
    kind: EventKind.fromWire(json['kind'] as String),
    hijri: switch (json['hijri']) {
      null => null,
      final value => HijriDate.fromJson(
        Map<String, Object?>.from(value as Map),
      ),
    },
    dates: _list(json['dates'], EventDate.fromJson),
    mark: json['kind'] == 'occasion' ? EventMark.fromWire(json['mark']) : null,
  );

  final String id;
  final String title;
  final EventKind kind;

  /// The event's own Hijri date, which may differ from the day's computed one.
  /// Null for an event with a fixed English date.
  final HijriDate? hijri;
  final List<EventDate> dates;

  /// Only an occasion has one.
  final EventMark? mark;
}

/// A class the member teaches or attends, with its weekly times.
class ShownClass {
  const ShownClass({
    required this.id,
    required this.code,
    required this.schedules,
  });

  factory ShownClass.fromJson(Map<String, Object?> json) => ShownClass(
    id: json['id'] as int,
    code: json['code'] as String,
    schedules: _list(json['schedules'], ClassSchedule.fromJson),
  );

  final int id;
  final String code;
  final List<ClassSchedule> schedules;

  Map<String, Object?> toJson() => {
    'id': id,
    'code': code,
    'schedules': [for (final schedule in schedules) schedule.toJson()],
  };
}

/// The days of meetings saved with a calendar fetched at [fetchedAt]: what any
/// day of the present month's grid needs, within the server's 100 days a call.
(DateTime, DateTime) meetingDays(DateTime fetchedAt) => (
  DateTime.utc(fetchedAt.year, fetchedAt.month, fetchedAt.day - 40),
  DateTime.utc(fetchedAt.year, fetchedAt.month, fetchedAt.day + 59),
);

/// The calendar as last fetched: what the screen shows, online or offline.
class EventCalendar {
  const EventCalendar({
    required this.fetchedAt,
    required this.calendars,
    required this.events,
    required this.classes,
    this.meetings = const [],
  });

  /// [answer] is the body of `GET /calendar`.
  factory EventCalendar.fromAnswer(
    Map<String, Object?> answer, {
    required DateTime fetchedAt,
    required List<ShownClass> classes,
    List<MeetingSummary> meetings = const [],
  }) => EventCalendar(
    fetchedAt: fetchedAt,
    calendars: _list(answer['calendars'], OfferedCalendar.fromJson),
    events: _list(answer['events'], ListedEvent.fromJson),
    classes: classes,
    meetings: meetings,
  );

  /// The saved copy: the server's answer as sent, with when it was fetched and
  /// the shown classes.
  factory EventCalendar.fromSaved(Map<String, Object?> json) =>
      EventCalendar.fromAnswer(
        Map<String, Object?>.from(json['answer'] as Map),
        fetchedAt: DateTime.parse(json['fetchedAt'] as String),
        classes: _list(json['classes'], ShownClass.fromJson),
        // A copy saved by an earlier build has none.
        meetings: _list(json['meetings'] ?? const [], MeetingSummary.fromJson),
      );

  final DateTime fetchedAt;
  final List<OfferedCalendar> calendars;
  final List<ListedEvent> events;
  final List<ShownClass> classes;

  /// The meetings the member is invited to, of [meetingDays] around
  /// [fetchedAt].
  final List<MeetingSummary> meetings;
}
