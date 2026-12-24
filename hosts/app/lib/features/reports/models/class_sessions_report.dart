// `GET /reports/class-sessions` and `GET /reports/class-sessions/{id}` (#592):
// the same figures as the web page class_sessions_report.php, from the
// server's MisModel.
//
// Strict about the envelope, tolerant about the rows, as for the other
// reports: a body that is not this report throws, so the screen offers a retry.

/// One class with how many sessions it has recorded and what the last covered.
class ClassSessionsClass {
  const ClassSessionsClass({
    required this.classId,
    required this.className,
    required this.level,
    required this.teacher,
    required this.totalSessions,
    required this.lastDate,
    required this.lastQuran,
    required this.lastTopics,
  });

  final int classId;
  final String className;
  final String level;
  final String teacher;
  final int totalSessions;

  /// `YYYY-MM-DD`, null for a class with no session.
  final String? lastDate;
  final String lastQuran;

  /// Subject to topic for the last session, only the subjects it covered.
  final Map<String, String> lastTopics;

  factory ClassSessionsClass.fromJson(Map<String, dynamic> json) {
    String s(String key) => (json[key] as String?) ?? '';
    final topics = {
      'Arabic': s('lastArabic'),
      'Aqaed': s('lastAqaed'),
      'Ahkam': s('lastAhkam'),
      'Akhlaq': s('lastAkhlaq'),
      'Other': s('lastOther'),
    }..removeWhere((_, topic) => topic.isEmpty);
    return ClassSessionsClass(
      classId: (json['classId'] as num?)?.toInt() ?? 0,
      className: s('class'),
      level: s('level'),
      teacher: s('teacher'),
      totalSessions: (json['totalSessions'] as num?)?.toInt() ?? 0,
      lastDate: json['lastDate'] as String?,
      lastQuran: s('lastQuran'),
      lastTopics: topics,
    );
  }
}

class ClassSessionsReport {
  const ClassSessionsReport({
    required this.gender,
    required this.levels,
    required this.classes,
  });

  /// 1 gents, 2 ladies: the gender the server answered for.
  final int gender;
  final List<String> levels;
  final List<ClassSessionsClass> classes;

  /// Throws [FormatException] when [body] is not this report.
  factory ClassSessionsReport.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['classes'] is! List) {
      throw const FormatException('class sessions: unexpected response');
    }
    return ClassSessionsReport(
      gender: (body['gender'] as num?)?.toInt() ?? 1,
      levels: [
        if (body['levels'] is List)
          for (final level in body['levels'] as List)
            if (level is String) level,
      ],
      classes: [
        for (final c in body['classes'] as List)
          if (c is Map<String, dynamic>) ClassSessionsClass.fromJson(c),
      ],
    );
  }
}

/// One recorded session of a class.
class ClassSession {
  const ClassSession({
    required this.date,
    required this.held,
    required this.reason,
    required this.quran,
    required this.topics,
    this.duration,
    this.present,
    this.marked,
    this.subjects = const [],
  });

  /// `YYYY-MM-DD`.
  final String date;
  final bool held;

  /// Why a session was not held; null when it was, or none was given.
  final String? reason;
  final String quran;

  /// Subject to topic, only the subjects the session covered.
  final Map<String, String> topics;

  /// Minutes; null when none was filed.
  final int? duration;

  /// Students present, and students marked at all; null from a server that
  /// does not send them.
  final int? present;
  final int? marked;

  /// The subjects the session is flagged as having taught: `arabic`, `aqaed`,
  /// `ahkam`, `akhlaq`, `other`.
  final List<String> subjects;

  factory ClassSession.fromJson(Map<String, dynamic> json) {
    String s(String key) => (json[key] as String?) ?? '';
    final topics = {
      'Arabic': s('arabic'),
      'Aqaed': s('aqaed'),
      'Ahkam': s('ahkam'),
      'Akhlaq': s('akhlaq'),
      'Other': s('other'),
    }..removeWhere((_, topic) => topic.isEmpty);
    return ClassSession(
      date: s('date'),
      held: json['held'] as bool? ?? false,
      reason: json['reason'] as String?,
      quran: s('quran'),
      topics: topics,
      duration: (json['duration'] as num?)?.toInt(),
      present: (json['present'] as num?)?.toInt(),
      marked: (json['marked'] as num?)?.toInt(),
      subjects: _strings(json['subjects']),
    );
  }
}

List<String> _strings(dynamic list) => [
  if (list is List)
    for (final value in list)
      if (value is String) value,
];

/// One class's sessions, newest first, and the period they were asked for.
class ClassSessionHistory {
  const ClassSessionHistory({
    required this.sessions,
    this.from,
    this.to,
    this.notFilled = const [],
  });

  final List<ClassSession> sessions;

  /// The days the server counted, `YYYY-MM-DD`; null when it counted all.
  final String? from;
  final String? to;

  /// Days of the period with no form filed, oldest first.
  final List<String> notFilled;

  /// Throws [FormatException] when [body] is not a class's history.
  factory ClassSessionHistory.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['sessions'] is! List) {
      throw const FormatException('class sessions: unexpected response');
    }
    return ClassSessionHistory(
      sessions: [
        for (final s in body['sessions'] as List)
          if (s is Map<String, dynamic>) ClassSession.fromJson(s),
      ],
      from: body['from'] as String?,
      to: body['to'] as String?,
      notFilled: _strings(body['notFilled']),
    );
  }
}
