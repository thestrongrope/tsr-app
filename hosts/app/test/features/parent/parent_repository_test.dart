import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/parent/repositories/parent_repository.dart';

/// Answers every GET with [answer] and records the paths asked for.
class _AnsweringApi implements ApiClient {
  _AnsweringApi(this.answer);

  final Map<String, dynamic> answer;
  final List<String> paths = [];

  @override
  Future<T> get<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    paths.add(path);
    return answer as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  test('a child\'s sessions are read from the "history" of the answer', () async {
    // The shape of domains/classes/spec/tests/child-attendance.hurl.
    final api = _AnsweringApi({
      'summary': {
        'total_sessions': 2,
        'attended_sessions': 1,
        'attendance_percentage': 50.0,
        'total_recitation': 5,
      },
      'history': [
        {'date': '2025-09-20', 'duration': 45, 'present': true, 'recitation': 5},
        {'date': '2025-09-06', 'duration': 60, 'present': false, 'recitation': 0},
      ],
    });

    final history = await ParentRepository(
      apiClient: api,
    ).getChildAttendance(900322, 9301);

    expect(api.paths.single, contains('/me/children/900322/classes/9301/attendance'));
    expect(history.map((s) => s.date), ['2025-09-20', '2025-09-06']);
    expect(history.map((s) => s.present), [true, false]);
    expect(history.map((s) => s.recitation), [5, 0]);
  });
}
