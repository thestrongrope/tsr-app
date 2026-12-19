import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/services/app_analytics.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';
import 'package:the_strong_rope/features/mcq_manage/services/mcq_source_store.dart';

/// A server that gives every new MCQ the next id and accepts every publish.
class _Api extends Fake implements ApiClient {
  int nextId = 40;
  bool refusePublish = false;

  @override
  Future<T> post<T>(
    String endpoint, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    if (endpoint.contains('publish')) {
      if (refusePublish) throw const ApiException('No questions', 422);
      return <String, dynamic>{} as T;
    }
    return <String, dynamic>{'id': ++nextId} as T;
  }
}

/// `mcq_published` says where the MCQ came from. The server does not record
/// that, so the device remembers it from the moment the MCQ is made until it is
/// published.
void main() {
  late Directory dir;
  late Box box;
  late _Api api;
  late List<String> events;

  McqManageRepository repository() =>
      McqManageRepository(apiClient: api, sources: McqSourceStore(box));

  setUp(() async {
    dir = await Directory.systemTemp.createTemp('hive_mcq_source');
    Hive.init(dir.path);
    box = await Hive.openBox(AppConstants.settingsBoxKey);
    api = _Api();
    events = [];
    AppAnalytics.sink = (name, parameters) async =>
        events.add('$name $parameters');
  });

  tearDown(() async {
    AppAnalytics.resetSink();
    await Hive.close();
    await dir.delete(recursive: true);
  });

  test('an MCQ the teacher wrote is published as "own"', () async {
    final id = await repository().createQuiz(7, name: 'Week 1', topic: 'Salah');
    await repository().publishQuiz(id);

    expect(events, ['mcq_published {source: own}']);
  });

  test('an MCQ copied from another class is published as "copied"', () async {
    final id = await repository().copyQuiz(12, 7);
    await repository().publishQuiz(id);

    expect(events, ['mcq_published {source: copied}']);
  });

  test('a standard MCQ is published as "standard"', () async {
    final id = await repository().copyStandardQuiz(7, 3);
    await repository().publishQuiz(id);

    expect(events, ['mcq_published {source: standard}']);
  });

  test('the source is remembered across a restart of the app', () async {
    final id = await repository().copyStandardQuiz(7, 3);
    await Hive.close();
    box = await Hive.openBox(AppConstants.settingsBoxKey);

    await repository().publishQuiz(id);

    expect(events, ['mcq_published {source: standard}']);
  });

  test('an MCQ made elsewhere is published as "unknown"', () async {
    await repository().publishQuiz(99);

    expect(events, ['mcq_published {source: unknown}']);
  });

  test('a refused publish sends nothing and keeps the source', () async {
    final id = await repository().createQuiz(7, name: 'Week 1', topic: 'Salah');
    api.refusePublish = true;
    await expectLater(
      repository().publishQuiz(id),
      throwsA(isA<ApiException>()),
    );
    expect(events, isEmpty);

    api.refusePublish = false;
    await repository().publishQuiz(id);

    expect(events, ['mcq_published {source: own}']);
  });

  test('once published, the source is forgotten', () async {
    final id = await repository().createQuiz(7, name: 'Week 1', topic: 'Salah');
    await repository().publishQuiz(id);

    expect(McqSourceStore(box).take(id), McqSource.unknown);
  });
}
