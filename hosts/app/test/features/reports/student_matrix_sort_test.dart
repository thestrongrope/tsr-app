import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/reports/models/student_matrix.dart';

StudentMatrixRow _row(String name, {int? attendance, int? mcqScore}) =>
    StudentMatrixRow(
      token: '101',
      name: name,
      level: 'ABUZAR',
      className: 'A1',
      teacher: 'Tea Cher',
      attendance: attendance,
      mcqAttempted: 99,
      mcqScore: mcqScore,
      conduction: null,
      teaches: null,
    );

List<String> _names(List<StudentMatrixRow> rows) => [
  for (final r in rows) r.name,
];

void main() {
  // MATRIX-R38, R39
  group('sortMatrixRows', () {
    final rows = [
      _row('Zed', attendance: 70, mcqScore: 20),
      _row('Amy', attendance: null, mcqScore: 90),
      _row('Bob', attendance: 95, mcqScore: null),
      _row('Cat', attendance: 70, mcqScore: 20),
      _row('Dan', attendance: 0, mcqScore: 0),
    ];

    test('name keeps the order the server sent', () {
      expect(_names(sortMatrixRows(rows, MatrixSort.name)), [
        'Zed',
        'Amy',
        'Bob',
        'Cat',
        'Dan',
      ]);
    });

    test('attendance is highest first, none last, ties keep order', () {
      expect(_names(sortMatrixRows(rows, MatrixSort.attendance)), [
        'Bob',
        'Zed',
        'Cat',
        'Dan',
        'Amy',
      ]);
    });

    test('MCQ score is highest first, none last, ties keep order', () {
      expect(_names(sortMatrixRows(rows, MatrixSort.mcqScore)), [
        'Amy',
        'Zed',
        'Cat',
        'Dan',
        'Bob',
      ]);
    });

    test('sorts on the score, not on MCQs attempted', () {
      final two = [_row('Low', mcqScore: 10), _row('High', mcqScore: 80)];
      expect(_names(sortMatrixRows(two, MatrixSort.mcqScore)), ['High', 'Low']);
    });

    test('does not change the list it is given', () {
      final before = _names(rows);
      sortMatrixRows(rows, MatrixSort.attendance);
      expect(_names(rows), before);
    });
  });
}
