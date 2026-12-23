// `GET /reports/students/{token}/rows` and
// `GET /reports/student-matrix/{token}/rows` (416): one student's sessions and
// MCQs in one class over a period, the rows behind the figures of those two
// reports.
//
// Strict about the envelope, tolerant about the rows, as for the other reports.

/// The report whose figures are opened; each has its own route.
enum StudentRowsSource { performance, matrix }

class SessionRow {
  const SessionRow({
    required this.date,
    required this.present,
    required this.recitation,
  });

  /// `YYYY-MM-DD`.
  final String date;
  final bool present;
  final int recitation;

  factory SessionRow.fromJson(Map<String, dynamic> json) => SessionRow(
    date: json['date'] as String? ?? '',
    present: json['present'] == true,
    recitation: (json['recitation'] as num?)?.toInt() ?? 0,
  );
}

class McqRow {
  const McqRow({
    required this.name,
    required this.topic,
    required this.publishedOn,
    required this.answered,
    required this.correct,
    required this.questions,
  });

  final String name;
  final String topic;
  final String publishedOn;
  final bool answered;
  final int correct;
  final int questions;

  factory McqRow.fromJson(Map<String, dynamic> json) => McqRow(
    name: json['name'] as String? ?? '',
    topic: json['topic'] as String? ?? '',
    publishedOn: json['publishedOn'] as String? ?? '',
    answered: json['answered'] == true,
    correct: (json['correct'] as num?)?.toInt() ?? 0,
    questions: (json['questions'] as num?)?.toInt() ?? 0,
  );
}

class RecitedRow {
  const RecitedRow({
    required this.date,
    required this.className,
    required this.recitation,
  });

  final String date;
  final String className;
  final int recitation;

  factory RecitedRow.fromJson(Map<String, dynamic> json) => RecitedRow(
    date: json['date'] as String? ?? '',
    className: json['class'] as String? ?? '',
    recitation: (json['recitation'] as num?)?.toInt() ?? 0,
  );
}

class TaughtRow {
  const TaughtRow({
    required this.date,
    required this.className,
    required this.held,
    required this.reason,
  });

  final String date;
  final String className;
  final bool held;
  final String? reason;

  factory TaughtRow.fromJson(Map<String, dynamic> json) => TaughtRow(
    date: json['date'] as String? ?? '',
    className: json['class'] as String? ?? '',
    held: json['held'] == true,
    reason: json['reason'] as String?,
  );
}

class StudentRows {
  const StudentRows({
    required this.token,
    required this.name,
    required this.className,
    required this.level,
    required this.from,
    required this.to,
    required this.countedFrom,
    required this.sessions,
    required this.mcqs,
    required this.recited,
    required this.taught,
  });

  final String token;
  final String name;
  final String className;
  final String level;

  /// `YYYY-MM-DD`, the first and last day the server counted.
  final String from;
  final String to;

  /// The day counting starts for this student; later than [from] for one who
  /// joined during the period.
  final String countedFrom;
  final List<SessionRow> sessions;
  final List<McqRow> mcqs;

  /// Null when the server gave no list: not this report's figure, or not rows
  /// this person may open. An empty list is none.
  final List<RecitedRow>? recited;
  final List<TaughtRow>? taught;

  /// Throws [FormatException] when [body] is not one student's rows.
  factory StudentRows.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> ||
        body['sessions'] is! List ||
        body['mcqs'] is! List) {
      throw const FormatException('student rows: unexpected response');
    }
    return StudentRows(
      token: '${body['token'] ?? ''}',
      name: body['name'] as String? ?? '',
      className: body['class'] as String? ?? '',
      level: body['level'] as String? ?? '',
      from: body['from'] as String? ?? '',
      to: body['to'] as String? ?? '',
      countedFrom: body['countedFrom'] as String? ?? '',
      sessions: _list(body['sessions'], SessionRow.fromJson),
      mcqs: _list(body['mcqs'], McqRow.fromJson),
      recited: body['recited'] is List
          ? _list(body['recited'], RecitedRow.fromJson)
          : null,
      taught: body['taught'] is List
          ? _list(body['taught'], TaughtRow.fromJson)
          : null,
    );
  }

  static List<T> _list<T>(
    dynamic rows,
    T Function(Map<String, dynamic>) fromJson,
  ) => [
    for (final r in rows as List)
      if (r is Map<String, dynamic>) fromJson(r),
  ];
}
