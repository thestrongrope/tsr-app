import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/services/app_analytics.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';

/// A server that accepts every publish unless told to refuse.
class _Api extends Fake implements ApiClient {
  bool refusePublish = false;

  @override
  Future<T> post<T>(
    String endpoint, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    if (refusePublish) throw const ApiException('No questions', 422);
    return <String, dynamic>{} as T;
  }
}

McqManageQuiz _quiz(Object? source) => McqManageQuiz.fromJson({
  'id': 41,
  'code': 'ABC',
  'name': 'Week 1',
  'classId': 7,
  'createdAt': '2026-12-01 10:00:00',
  'source': ?source,
});

/// `mcq_published` says where the MCQ came from. The server records that and
/// gives it with the class's MCQ list (issue 373); the device keeps no record.
void main() {
  late _Api api;
  late List<String> events;

  setUp(() {
    api = _Api();
    events = [];
    AppAnalytics.sink = (name, parameters) async =>
        events.add('$name $parameters');
  });

  tearDown(AppAnalytics.resetSink);

  test('TC-MCQSRC-R5-01: the list gives each MCQ its source', () {
    expect(_quiz('own').source, McqSource.own);
    expect(_quiz('copied').source, McqSource.copied);
    expect(_quiz('standard').source, McqSource.standard);
  });

  test('TC-MCQSRC-R6-01: no source or a strange one is "unknown"', () {
    expect(_quiz(null).source, McqSource.unknown);
    expect(_quiz('borrowed').source, McqSource.unknown);
    expect(_quiz(3).source, McqSource.unknown);
  });

  test('TC-MCQSRC-R5-02: a publish sends the source of the MCQ', () async {
    final repository = McqManageRepository(apiClient: api);

    await repository.publishQuiz(41, source: _quiz('copied').source);
    await repository.publishQuiz(42, source: _quiz('standard').source);
    await repository.publishQuiz(43, source: _quiz('own').source);

    expect(events, [
      'mcq_published {source: copied}',
      'mcq_published {source: standard}',
      'mcq_published {source: own}',
    ]);
  });

  test('TC-MCQSRC-R6-02: without a source the MCQ is still published, as '
      '"unknown"', () async {
    await McqManageRepository(apiClient: api).publishQuiz(41);

    expect(events, ['mcq_published {source: unknown}']);
  });

  test('a refused publish sends nothing', () async {
    api.refusePublish = true;

    await expectLater(
      McqManageRepository(
        apiClient: api,
      ).publishQuiz(41, source: McqSource.own),
      throwsA(isA<ApiException>()),
    );

    expect(events, isEmpty);
  });
}
