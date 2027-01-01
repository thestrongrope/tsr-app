/// The answers of the `/me/meetings` routes (issue 200,
/// `domains/access/spec/api.yaml`).
library;

typedef Json = Map<String, dynamic>;

enum MeetingMark {
  present('present', 'Present'),
  absent('absent', 'Absent'),
  excused('excused', 'Excused');

  const MeetingMark(this.wire, this.label);

  final String wire;
  final String label;

  /// Null for somebody not marked.
  static MeetingMark? fromWire(Object? value) =>
      value == null ? null : values.firstWhere((m) => m.wire == value);
}

/// A meeting as a list shows it.
class MeetingSummary {
  MeetingSummary.fromJson(Json json)
    : id = json['id'] as int,
      teamId = (json['team'] as Map?)?['id'] as int?,
      groupId = (json['group'] as Map?)?['id'] as int?,
      name = ((json['team'] ?? json['group']) as Map)['name'] as String,
      startsAt = DateTime.parse(json['starts_at'] as String),
      date = json['date'] as String,
      time = json['time'] as String,
      timezone = json['timezone'] as String,
      lengthMinutes = json['length_minutes'] as int,
      place = json['place'] as String?,
      link = json['link'] as String?,
      status = json['status'] as String,
      cancelReason = json['cancel_reason'] as String?,
      repeats = json['repeats'] as bool,
      invited = json['invited'] as bool,
      canChange = json['can_change'] as bool,
      canCancel = json['can_cancel'] as bool,
      canRecord = json['can_record'] as bool,
      waiting = json['waiting'] as bool;

  final int id;

  /// Exactly one of [teamId] and [groupId] is set.
  final int? teamId;
  final int? groupId;

  /// The team's or group's.
  final String name;

  /// The instant, in UTC.
  final DateTime startsAt;

  /// The wall time in [timezone], for the form.
  final String date;
  final String time;
  final String timezone;
  final int lengthMinutes;
  final String? place;
  final String? link;
  final String status;
  final String? cancelReason;
  final bool repeats;
  final bool invited;
  final bool canChange;
  final bool canCancel;
  final bool canRecord;

  /// Past its end, not recorded, and the caller may record it.
  final bool waiting;

  bool get cancelled => status == 'cancelled';
  bool get held => status == 'held';
  Duration get length => Duration(minutes: lengthMinutes);
}

class MeetingPerson {
  MeetingPerson.fromJson(Json json)
    : number = json['number'] as int?,
      name = json['name'] as String,
      invited = json['invited'] as String,
      mark = MeetingMark.fromWire(json['mark']),
      standsInFor = List<String>.from(json['stands_in_for'] as List),
      represented = json['represented'] as bool,
      you = json['you'] as bool;

  /// Sent only to those who may record the meeting.
  final int? number;
  final String name;
  final String invited;
  final MeetingMark? mark;
  final List<String> standsInFor;
  final bool represented;
  final bool you;

  bool get uninvited => invited == 'uninvited';
}

/// One meeting with its people.
class Meeting extends MeetingSummary {
  Meeting.fromJson(super.json)
    : agenda = json['agenda'] as String?,
      ledBy = json['led_by'] as String?,
      ledByNumber = json['led_by_number'] as int?,
      repeatUntil = json['repeat_until'] as String?,
      minutes = json['minutes'] as String?,
      people = [
        for (final p in json['people'] as List)
          MeetingPerson.fromJson(p as Json),
      ],
      super.fromJson();

  final String? agenda;
  final String? ledBy;
  final int? ledByNumber;
  final String? repeatUntil;
  final String? minutes;
  final List<MeetingPerson> people;
}
