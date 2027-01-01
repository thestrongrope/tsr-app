/// The answers of the report of overdue meetings (issue 200), which the server
/// works out. It holds no minutes, agenda, place or link.
library;

import '../../teams/models/teams.dart';

enum ReportKind {
  team('Team', 'teams'),
  group('Group', 'groups');

  const ReportKind(this.label, this.path);

  final String label;
  final String path;
}

enum ReportState {
  overdue('overdue'),
  onTime('on_time'),
  whenNeeded('when_needed'),
  doesNotMeet('does_not_meet'),
  notSet('not_set');

  const ReportState(this.wire);

  final String wire;
}

/// One team or group in the report. The dates are `yyyy-MM-dd`, as the
/// meeting's own zone has them.
class ReportEntry {
  const ReportEntry({
    required this.kind,
    required this.id,
    required this.name,
    required this.gender,
    required this.state,
    this.rhythm,
    this.overdueDays,
    this.lastHeld,
    this.next,
    this.waiting = 0,
    this.cancelledReason,
  });

  factory ReportEntry.fromJson(Json json) => ReportEntry(
    kind: ReportKind.values.byName(json['kind'] as String),
    id: json['id'] as int,
    name: json['name'] as String,
    gender: json['gender'] as int,
    state: ReportState.values.firstWhere((s) => s.wire == json['state']),
    rhythm: Rhythm.fromWire(json['rhythm']),
    overdueDays: json['overdue_days'] as int?,
    lastHeld: json['last_held'] as String?,
    next: json['next'] as String?,
    waiting: json['waiting'] as int,
    cancelledReason: json['cancelled_reason'] as String?,
  );

  final ReportKind kind;
  final int id;
  final String name;
  final int gender;
  final ReportState state;
  final Rhythm? rhythm;
  final int? overdueDays;
  final String? lastHeld;
  final String? next;
  final int waiting;
  final String? cancelledReason;
}

class MeetingReport {
  const MeetingReport({required this.genders, required this.entries});

  factory MeetingReport.fromJson(Object? body) {
    final json = body as Json;
    return MeetingReport(
      genders: List<int>.from(json['genders'] as List),
      entries: [
        for (final e in json['entries'] as List)
          ReportEntry.fromJson(e as Json),
      ],
    );
  }

  final List<int> genders;
  final List<ReportEntry> entries;
}

/// A past meeting: `held`, `cancelled` with its reason, or `waiting` to be
/// recorded.
typedef ReportMeeting = ({
  String date,
  String time,
  String state,
  String? reason,
});

/// One person's attendance: present [present] of [of] meetings.
typedef ReportShare = ({
  String name,
  int present,
  int of,
  int represented,
  int notMarked,
});

class ReportDetail {
  const ReportDetail({
    required this.entry,
    required this.meetings,
    required this.people,
  });

  factory ReportDetail.fromJson(Object? body) {
    final json = body as Json;
    return ReportDetail(
      entry: ReportEntry.fromJson(json['entry'] as Json),
      meetings: [
        for (final m in json['meetings'] as List)
          (
            date: m['date'] as String,
            time: m['time'] as String,
            state: m['state'] as String,
            reason: m['reason'] as String?,
          ),
      ],
      people: [
        for (final p in json['people'] as List)
          (
            name: p['name'] as String,
            present: p['present'] as int,
            of: p['of'] as int,
            represented: p['represented'] as int,
            notMarked: p['not_marked'] as int,
          ),
      ],
    );
  }

  final ReportEntry entry;
  final List<ReportMeeting> meetings;
  final List<ReportShare> people;
}
