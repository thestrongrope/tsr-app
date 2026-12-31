import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/saved_reports/models/report_history.dart';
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

const _run = {
  'id': 41,
  'ranAt': '2026-12-28T14:00:00Z',
  'app': 'Claude Code',
  'gender': 2,
  'level': 'BILAL',
  'country': 'India',
  'city': 'Mumbai',
  'search': 'sm',
  'from': '2026-12-01',
  'to': '2026-12-10',
  'datesChosen': true,
  'rows': 7,
};

const _entry = {
  'key': 'asked-12',
  'title': 'Held, of expected by level',
  'description': 'Only classes with city Mumbai.',
  'app': 'Claude Code',
  'lastRunAt': '2026-12-28T14:00:00Z',
  'times': 3,
  'canOpen': true,
  'canSave': false,
  'needsDays': true,
  'last': _run,
};

void main() {
  test('an entry of the history is read with all it holds', () {
    final entry = HistoryEntry.listFromJson({
      'entries': [_entry],
    }).single;

    expect(entry.key, 'asked-12');
    expect(entry.title, 'Held, of expected by level');
    expect(entry.description, 'Only classes with city Mumbai.');
    expect(entry.app, 'Claude Code');
    expect(entry.lastRunAt, DateTime.utc(2026, 12, 28, 14));
    expect(entry.times, 3);
    expect(
      (entry.canOpen, entry.canSave, entry.needsDays),
      (true, false, true),
    );
    final run = entry.last!;
    expect((run.id, run.rows, run.gender, run.datesChosen), (41, 7, 2, true));
    expect(
      (run.level, run.country, run.city, run.search, run.from, run.to),
      ('BILAL', 'India', 'Mumbai', 'sm', '2026-12-01', '2026-12-10'),
    );
    expect(entry.hasRuns, isTrue);
  });

  test('an entry kept before has no run to list, and a row that is not an '
      'entry is left out', () {
    final entries = HistoryEntry.listFromJson({
      'entries': [
        {'title': 'No key'},
        {
          'key': 'asked-1',
          'title': 'Held',
          'last': {'id': null, 'rows': null, 'search': 'sm'},
        },
        {'key': 'weekly', 'title': 'Weekly', 'last': null},
      ],
    });

    expect([for (final e in entries) e.key], ['asked-1', 'weekly']);
    expect(entries.first.hasRuns, isFalse);
    expect(entries.first.last!.search, 'sm');
    expect(entries.last.last, isNull);
    expect(
      () => HistoryEntry.listFromJson(<String, dynamic>{}),
      throwsFormatException,
    );
  });

  test('the runs of an entry are read, and a run without a number is left '
      'out', () {
    final history = ReportRuns.fromJson({
      'key': 'weekly',
      'title': 'Weekly',
      'canOpen': true,
      'runs': [
        _run,
        {'ranAt': '2026-12-28T14:00:00Z'},
      ],
    });

    expect((history.title, history.canOpen), ('Weekly', true));
    expect(history.runs.single.id, 41);
    expect(
      () => ReportRuns.fromJson(<String, dynamic>{}),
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
              'lastRunAt': '2026-12-28T14:00:00Z',
              'times': 3,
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
    expect(
      (reports[0].lastRunAt, reports[0].times),
      (DateTime.utc(2026, 12, 28, 14), 3),
    );
    expect((reports[1].lastRunAt, reports[1].times), (null, 0));
  });

  test(
    'the history, and the runs of an entry, are asked for with how many',
    () async {
      final list = _Api({
        'entries': [_entry],
      });
      final runs = _Api({
        'key': 'made-1',
        'title': 'T',
        'canOpen': true,
        'runs': [_run],
      });

      await SavedReportsRepository(apiClient: list).history(200);
      await SavedReportsRepository(apiClient: runs).runs('made-1', 200);

      expect(
        (list.calls.single.$1, list.calls.single.$2),
        ('GET', '/report-history'),
      );
      expect(list.calls.single.$3, {'count': 200});
      expect(runs.calls.single.$2, '/report-history/made-1');
      expect(runs.calls.single.$3, {'count': 200});
    },
  );

  test('the first run of a page says it was opened', () async {
    Future<Object?> sent({required bool opened}) async {
      final api = _Api({
        'title': 'T',
        'scopeNote': '',
        'filters': {
          'gender': {'value': 1, 'choices': <int>[]},
          'level': {'choices': <String>[]},
        },
        'columns': <Object>[],
        'rows': <Object>[],
      });
      await SavedReportsRepository(apiClient: api).run('k', opened: opened);
      return api.calls.single.$3;
    }

    expect(await sent(opened: true), {'opened': 1});
    expect(await sent(opened: false), <String, dynamic>{});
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

  test('removing an entry, one run, and setting a short name', () async {
    final api = _Api();
    final reports = SavedReportsRepository(apiClient: api);

    await reports.removeHistory('asked-12');
    await reports.removeRun('made-7', 41);
    await reports.setShortName('made-7', null);

    expect(
      [for (final c in api.calls) (c.$1, c.$2)],
      [
        ('DELETE', '/report-history/asked-12'),
        ('DELETE', '/report-history/made-7/runs/41'),
        ('PUT', '/saved-reports/made-7/short-name'),
      ],
    );
    expect(api.calls[2].$3, {'shortName': null});
  });

  test('the address of a report carries the filters of a run', () {
    expect(
      AppRoutes.adminSavedReportPath('asked-12'),
      '/admin/reports/saved/asked-12',
    );
    final address = Uri.parse(
      AppRoutes.adminSavedReportPath(
        'asked-12',
        gender: 2,
        level: 'BILAL',
        country: 'India',
        city: 'Mumbai',
        search: 'sm & co',
        from: '2026-12-01',
        to: '2026-12-10',
      ),
    );
    expect(address.path, '/admin/reports/saved/asked-12');
    expect(address.queryParameters, {
      'gender': '2',
      'level': 'BILAL',
      'country': 'India',
      'city': 'Mumbai',
      'search': 'sm & co',
      'from': '2026-12-01',
      'to': '2026-12-10',
    });
    expect(
      AppRoutes.adminReportRunsPath('made-7'),
      '/admin/reports/queries/made-7',
    );
  });
}
