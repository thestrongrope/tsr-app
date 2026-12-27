import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';

import '../../support/saved_report_list.dart';

/// Answers every GET with [answer] and records what was asked for.
class _AnsweringApi implements ApiClient {
  _AnsweringApi(this.answer);

  final Object answer;
  final List<(String, Map<String, dynamic>?)> asked = [];

  @override
  Future<T> get<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    asked.add((path, queryParameters));
    return answer as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Map<String, dynamic> _body() => {
  'key': 'k',
  'version': 1,
  'title': 'T',
  'description': 'D',
  'scopeNote': 'Only yours.',
  'filters': {
    'gender': {
      'value': 2,
      'choices': [1, 2],
    },
    'level': {
      'value': null,
      'choices': ['AMMAR'],
    },
    'search': null,
  },
  'columns': [
    {'key': 'a', 'label': 'A', 'kind': 'text', 'rule': null, 'opens': false},
    {'key': 'b', 'label': 'B', 'kind': 'percent', 'rule': 'R.', 'opens': true},
  ],
  'rows': [
    {
      'id': 7,
      'cells': ['x', 50.0],
    },
    {
      'id': 8,
      'cells': <dynamic>['y'],
    },
    {
      'cells': <dynamic>['no id'],
    },
    'junk',
  ],
};

void main() {
  test(
    'the list is asked for once, without filters, and keeps its order',
    () async {
      final api = _AnsweringApi(savedReportListBody());

      final groups = await SavedReportsRepository(apiClient: api).list();

      expect(api.asked, [('/saved-reports', null)]);
      expect(groups.map((g) => g.title), [
        'Weekly check (new)',
        'Class reports (new)',
      ]);
      expect(groups.first.reports.first.key, 'forms-not-filled');
      expect(
        groups.first.reports.first.description,
        'Line of forms-not-filled',
      );
    },
  );

  test('an answer that is not a list throws', () {
    for (final body in <Object>['nope', <String, dynamic>{}]) {
      expect(
        SavedReportsRepository(apiClient: _AnsweringApi(body)).list(),
        throwsFormatException,
      );
    }
  });

  test('TC-REP-R3-03 the run sends the gender, level and search', () async {
    final api = _AnsweringApi(_body());

    await SavedReportsRepository(
      apiClient: api,
    ).run('mcq-adherence', gender: 2, level: 'AMMAR', search: 'sm');

    final (path, query) = api.asked.single;
    expect(path, '/saved-reports/mcq-adherence');
    expect(query, {'gender': 2, 'level': 'AMMAR', 'search': 'sm'});
  });

  test('a filter that is not set is not sent', () async {
    final api = _AnsweringApi(_body());

    await SavedReportsRepository(apiClient: api).run('k', search: '');

    expect(api.asked.single.$2, isEmpty);
  });

  test('the rows and the file send what was asked', () async {
    final rows = _AnsweringApi({
      'title': 'SM2',
      'figure': 'B',
      'columns': <dynamic>[],
      'rows': <dynamic>[],
    });
    await SavedReportsRepository(
      apiClient: rows,
    ).rows('k', 7, figure: 'b', gender: 2);
    expect(rows.asked.single.$1, '/saved-reports/k/rows/7');
    expect(rows.asked.single.$2, {'figure': 'b', 'gender': 2});

    final file = _AnsweringApi(<int>[1]);
    await SavedReportsRepository(
      apiClient: file,
    ).download('k', format: 'pdf', gender: 1, level: 'AMMAR', search: 'sm');
    expect(file.asked.single.$1, '/saved-reports/k/download');
    expect(file.asked.single.$2, {
      'format': 'pdf',
      'gender': 1,
      'level': 'AMMAR',
      'search': 'sm',
    });
  });

  test('a body that is not a report is refused', () {
    for (final body in <dynamic>[
      null,
      <String, dynamic>{},
      _body()..remove('filters'),
      _body()..['columns'] = [1],
      _body()..remove('rows'),
    ]) {
      expect(() => SavedReport.fromJson(body), throwsFormatException);
    }
  });

  test('a bad row is left out and a short one is padded', () {
    final report = SavedReport.fromJson(_body());

    expect(report.rows.map((r) => r.id), [7, 8]);
    expect(report.rows.last.cells, ['y', null]);
    expect(report.columns.last.kind, SavedColumnKind.percent);
  });

  test('cells are written by their kind', () {
    String text(SavedColumnKind kind, Object? cell) => SavedColumn(
      key: 'k',
      label: 'L',
      kind: kind,
      rule: null,
      opens: false,
    ).format(cell);

    expect(text(SavedColumnKind.percent, 50.0), '50%');
    expect(text(SavedColumnKind.percent, 33.3), '33.3%');
    expect(text(SavedColumnKind.number, 3.0), '3');
    expect(text(SavedColumnKind.text, 'SM2'), 'SM2');
    expect(text(SavedColumnKind.text, null), '—');
  });

  test('TC-REP-R45 the country, city and dates are sent by the run, the rows '
      'and the file', () async {
    final run = _AnsweringApi(_body());
    await SavedReportsRepository(apiClient: run).run(
      'k',
      country: 'India',
      city: 'Mumbai',
      from: '2026-12-01',
      to: '2026-12-10',
    );
    const places = {
      'country': 'India',
      'city': 'Mumbai',
      'from': '2026-12-01',
      'to': '2026-12-10',
    };
    expect(run.asked.single.$2, places);

    final rows = _AnsweringApi({
      'title': 'SM2',
      'figure': 'B',
      'columns': <dynamic>[],
      'rows': <dynamic>[],
    });
    await SavedReportsRepository(apiClient: rows).rows(
      'k',
      7,
      figure: 'b',
      gender: 2,
      from: '2026-12-01',
      to: '2026-12-10',
    );
    expect(rows.asked.single.$2, {
      'figure': 'b',
      'gender': 2,
      'from': '2026-12-01',
      'to': '2026-12-10',
    });

    final file = _AnsweringApi(<int>[1]);
    await SavedReportsRepository(apiClient: file).download(
      'k',
      format: 'xlsx',
      country: 'India',
      city: 'Mumbai',
      from: '2026-12-01',
      to: '2026-12-10',
    );
    expect(file.asked.single.$2, {'format': 'xlsx', ...places});
  });

  test('TC-REP-R10-03 the period, country, city and date kind are read', () {
    final body = _body();
    body['filters'] = <String, dynamic>{
      ...body['filters'] as Map<String, dynamic>,
      'country': {
        'value': 'India',
        'choices': ['India'],
      },
      'city': {
        'value': null,
        'choices': ['Mumbai'],
      },
      'period': {'from': '2026-11-27', 'to': '2026-12-24', 'canChange': true},
    };
    (body['columns'] as List).add({
      'key': 'd',
      'label': 'D',
      'kind': 'date',
      'rule': null,
      'opens': false,
    });

    final report = SavedReport.fromJson(body);

    expect(report.filters.country.value, 'India');
    expect(report.filters.city.value, isNull);
    expect(report.filters.city.choices, ['Mumbai']);
    expect(report.filters.period?.from, '2026-11-27');
    expect(report.filters.period?.to, '2026-12-24');
    expect(report.filters.period?.canChange, isTrue);
    expect(report.columns.last.format('2026-12-03'), '3 Dec 2026');
    expect(report.columns.last.format('soon'), 'soon');
    expect(report.columns.last.format(null), '—');
  });

  test('an answer without the new fields is still a report', () {
    final filters = SavedReport.fromJson(_body()).filters;

    expect(filters.period, isNull);
    expect(filters.country.choices, isEmpty);
    expect(filters.city.choices, isEmpty);
  });

  test('a filter or period that is there but wrong is refused', () {
    for (final (name, value) in <(String, Object)>[
      ('country', 'India'),
      ('city', {'value': null}),
      ('period', {'from': '2026-11-27', 'canChange': true}),
    ]) {
      final body = _body();
      body['filters'] = <String, dynamic>{
        ...body['filters'] as Map<String, dynamic>,
        name: value,
      };
      expect(() => SavedReport.fromJson(body), throwsFormatException);
    }
  });
}
