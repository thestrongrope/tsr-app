import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/reports/models/student_rows.dart';
import 'package:the_strong_rope/features/reports/repositories/reports_repository.dart';

/// Answers every GET with no rows and records what was asked for.
class _AnsweringApi implements ApiClient {
  final List<(String, Map<String, dynamic>?)> asked = [];

  @override
  Future<T> get<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    asked.add((path, queryParameters));
    return <String, dynamic>{'sessions': <dynamic>[], 'mcqs': <dynamic>[]} as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  test('the performance rows send the class, gender and days', () async {
    final api = _AnsweringApi();

    await ReportsRepository(apiClient: api).getStudentRows(
      source: StudentRowsSource.performance,
      token: '900101',
      classId: 12,
      gender: 2,
      from: '2026-11-01',
      to: '2026-11-30',
    );

    final (path, query) = api.asked.single;
    expect(path, '/reports/students/900101/rows');
    expect(query, {
      'class_id': 12,
      'gender': 2,
      'from': '2026-11-01',
      'to': '2026-11-30',
    });
  });

  test('the matrix rows leave out what was not given', () async {
    final api = _AnsweringApi();

    await ReportsRepository(apiClient: api).getStudentRows(
      source: StudentRowsSource.matrix,
      token: '900101',
      classId: 12,
    );

    final (path, query) = api.asked.single;
    expect(path, '/reports/student-matrix/900101/rows');
    expect(query, {'class_id': 12});
  });
}
