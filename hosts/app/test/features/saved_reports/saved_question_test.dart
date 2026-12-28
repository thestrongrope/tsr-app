import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_question.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report_list.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';

/// Records each call and answers it with [answer].
class _Api implements ApiClient {
  _Api([this.answer]);

  final Object? answer;
  final List<(String, String, Object?)> calls = [];

  @override
  Future<T> get<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    calls.add(('GET', path, queryParameters));
    return answer as T;
  }

  @override
  Future<T> post<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    calls.add(('POST', path, data));
    return answer as T;
  }

  @override
  Future<T> put<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    calls.add(('PUT', path, data));
    return answer as T;
  }

  @override
  Future<T> delete<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    calls.add(('DELETE', path, data));
    return answer as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

const _question = {
  'key': 'asked-12',
  'title': 'Held, of expected by level',
  'description': 'Only classes with city Mumbai.',
  'app': 'Claude Code',
  'askedAt': '2026-12-28T14:00:00Z',
  'times': 3,
  'search': 'sm',
  'from': '2026-12-01',
  'to': '2026-12-10',
  'canSave': false,
  'needsDays': true,
};

void main() {
  test('a latest query is read with all it holds', () {
    final question = SavedQuestion.listFromJson({
      'questions': [_question],
    }).single;

    expect(question.key, 'asked-12');
    expect(question.title, 'Held, of expected by level');
    expect(question.description, 'Only classes with city Mumbai.');
    expect(question.app, 'Claude Code');
    expect(question.askedAt, DateTime.utc(2026, 12, 28, 14));
    expect(question.times, 3);
    expect(
      (question.search, question.from, question.to),
      ('sm', '2026-12-01', '2026-12-10'),
    );
    expect((question.canSave, question.needsDays), (false, true));
  });

  test('a row that is not a query is left out, and a body that is not a list '
      'throws', () {
    final questions = SavedQuestion.listFromJson({
      'questions': [
        {'title': 'No key'},
        {'key': 'asked-1', 'title': 'Held'},
      ],
    });

    expect(questions.single.key, 'asked-1');
    expect(questions.single.app, isNull);
    expect(
      () => SavedQuestion.listFromJson(<String, dynamic>{}),
      throwsFormatException,
    );
  });

  test('the list reads the short name, the app and whose it is, and does '
      'without them on an older server', () {
    final reports = SavedReportGroup.listFromJson({
      'groups': [
        {
          'title': 'Mine',
          'reports': [
            {
              'key': 'made-1',
              'title': 'New',
              'layout': 'table',
              'shortName': 'weekly',
              'madeWith': 'Claude',
              'mine': true,
            },
            {'key': 'made-2', 'title': 'Old', 'layout': 'table'},
          ],
        },
      ],
    }).single.reports;

    expect(
      (reports[0].shortName, reports[0].madeWith, reports[0].mine),
      ('weekly', 'Claude', true),
    );
    expect(
      (reports[1].shortName, reports[1].madeWith, reports[1].mine),
      (null, null, false),
    );
  });

  test('the latest queries are asked for with how many', () async {
    final api = _Api({
      'questions': [_question],
    });

    await SavedReportsRepository(apiClient: api).questions(20);

    final (method, path, sent) = api.calls.single;
    expect((method, path), ('GET', '/report-questions'));
    expect(sent, {'count': 20});
  });

  test('saving a query sends its short name, and the days only when '
      'chosen', () async {
    final api = _Api({'key': 'made-7'});
    final reports = SavedReportsRepository(apiClient: api);

    expect(
      await reports.saveQuestion('asked-12', shortName: 'weekly'),
      'made-7',
    );
    await reports.saveQuestion('asked-12', shortName: 'weekly', days: 7);

    expect(api.calls[0].$2, '/report-questions/asked-12/save');
    expect(api.calls[0].$3, {'shortName': 'weekly'});
    expect(api.calls[1].$3, {'shortName': 'weekly', 'days': 7});
  });

  test('removing a query and setting or clearing a short name', () async {
    final api = _Api();
    final reports = SavedReportsRepository(apiClient: api);

    await reports.removeQuestion('asked-12');
    await reports.setShortName('made-7', 'weekly');
    await reports.setShortName('made-7', null);

    expect(
      [for (final c in api.calls) (c.$1, c.$2)],
      [
        ('DELETE', '/report-questions/asked-12'),
        ('PUT', '/saved-reports/made-7/short-name'),
        ('PUT', '/saved-reports/made-7/short-name'),
      ],
    );
    expect(api.calls[1].$3, {'shortName': 'weekly'});
    expect(api.calls[2].$3, {'shortName': null});
  });

  test('a latest query\'s address carries its search and days', () {
    expect(
      AppRoutes.adminSavedReportPath('asked-12'),
      '/admin/reports/saved/asked-12',
    );
    final address = Uri.parse(
      AppRoutes.adminSavedReportPath(
        'asked-12',
        search: 'sm & co',
        from: '2026-12-01',
        to: '2026-12-10',
      ),
    );
    expect(address.path, '/admin/reports/saved/asked-12');
    expect(address.queryParameters, {
      'search': 'sm & co',
      'from': '2026-12-01',
      'to': '2026-12-10',
    });
  });
}
