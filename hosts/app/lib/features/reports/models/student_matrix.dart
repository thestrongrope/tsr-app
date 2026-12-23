// `GET /reports/student-matrix?months=3|6|12` (#1194): one row per student per
// Abuzar or Salman class, with attendance, MCQ and teaching figures. A figure
// the server could not compute is null and shows blank, never 0.
//
// Strict about the envelope, tolerant about the rows, as for the other reports.

/// The colour of a figure. One set for all four, printed as a legend.
enum MatrixBand { red, amber, green }

/// Red below 50, amber 50 to 79, green 80 and above; null has no colour.
MatrixBand? matrixBand(int? percent) {
  if (percent == null) return null;
  if (percent < 50) return MatrixBand.red;
  if (percent < 80) return MatrixBand.amber;
  return MatrixBand.green;
}

class StudentMatrixRow {
  const StudentMatrixRow({
    required this.token,
    required this.name,
    required this.level,
    required this.className,
    required this.teacher,
    required this.attendance,
    required this.mcqAttempted,
    required this.mcqScore,
    required this.conduction,
    required this.teaches,
    this.classId,
    this.conductionOpens = false,
  });

  final String token;
  final String name;
  final String level;
  final String className;
  final String teacher;

  /// Whole percentages, 0 to 100, or null when there was nothing to measure.
  final int? attendance;
  final int? mcqAttempted;
  final int? mcqScore;
  final int? conduction;

  /// The levels this student teaches, comma-separated, or null.
  final String? teaches;

  /// Null from a server that does not send it: nothing on the row opens.
  final int? classId;

  /// Whether every session behind [conduction] is one this person may open.
  final bool conductionOpens;

  factory StudentMatrixRow.fromJson(Map<String, dynamic> json) {
    int? n(String key) => (json[key] as num?)?.toInt();
    return StudentMatrixRow(
      token: json['token'] as String? ?? '',
      name: json['name'] as String? ?? '',
      level: json['level'] as String? ?? '',
      className: json['class'] as String? ?? '',
      teacher: json['teacher'] as String? ?? '',
      attendance: n('attendance'),
      mcqAttempted: n('mcqAttempted'),
      mcqScore: n('mcqScore'),
      conduction: n('conduction'),
      teaches: json['teaches'] as String?,
      classId: n('classId'),
      conductionOpens: json['conductionOpens'] == true,
    );
  }
}

class StudentMatrix {
  const StudentMatrix({
    required this.from,
    required this.to,
    required this.months,
    required this.rows,
  });

  /// `YYYY-MM-DD`, the first and last day of the period.
  final String from;
  final String to;
  final int months;
  final List<StudentMatrixRow> rows;

  /// Throws [FormatException] when [body] is not a student matrix.
  factory StudentMatrix.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['rows'] is! List) {
      throw const FormatException('student matrix: unexpected response');
    }
    return StudentMatrix(
      from: body['from'] as String? ?? '',
      to: body['to'] as String? ?? '',
      months: (body['months'] as num?)?.toInt() ?? 12,
      rows: [
        for (final r in body['rows'] as List)
          if (r is Map<String, dynamic>) StudentMatrixRow.fromJson(r),
      ],
    );
  }
}

/// How the matrix rows are ordered on screen. Chosen per visit.
enum MatrixSort {
  name('Name'),
  attendance('Attendance %'),
  mcqScore('MCQ score %');

  const MatrixSort(this.label);

  final String label;
}

/// A copy of [rows] in the order [sort] asks for. A percentage goes highest
/// first, a null last; ties (and [MatrixSort.name]) keep the server's order.
List<StudentMatrixRow> sortMatrixRows(
  List<StudentMatrixRow> rows,
  MatrixSort sort,
) {
  int? figure(StudentMatrixRow r) => switch (sort) {
    MatrixSort.name => null,
    MatrixSort.attendance => r.attendance,
    MatrixSort.mcqScore => r.mcqScore,
  };

  final indexed = [for (var i = 0; i < rows.length; i++) (i, rows[i])];
  if (sort != MatrixSort.name) {
    indexed.sort((a, b) {
      final x = figure(a.$2);
      final y = figure(b.$2);
      if (x == null && y == null) return a.$1.compareTo(b.$1);
      if (x == null) return 1;
      if (y == null) return -1;
      final byFigure = y.compareTo(x);
      return byFigure != 0 ? byFigure : a.$1.compareTo(b.$1);
    });
  }
  return [for (final e in indexed) e.$2];
}
