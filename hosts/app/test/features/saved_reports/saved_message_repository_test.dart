import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/saved_reports/models/saved_report.dart';
import 'package:the_strong_rope/features/saved_reports/repositories/saved_reports_repository.dart';

/// Answers every POST with [answer] and records what was sent.
class _AnsweringApi implements ApiClient {
  _AnsweringApi(this.answer);

  final Object answer;
  final List<(String, Object?)> sent = [];

  @override
  Future<T> post<T>(
    String path, {
    dynamic data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    sent.add((path, data as Object?));
    return answer as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

Map<String, dynamic> _report(List<Map<String, dynamic>> rows) => {
  'title': 'T',
  'scopeNote': 'S',
  'filters': {
    'gender': {
      'value': 1,
      'choices': [1],
    },
    'level': {'value': null, 'choices': <String>[]},
  },
  'columns': [
    {'key': 'a', 'label': 'A', 'kind': 'text'},
  ],
  'rows': rows,
};

void main() {
  test(
    'TC-REP-R27-01 a press asks for one class, with what it was given',
    () async {
      final api = _AnsweringApi({'text': 'Hello', 'number': '+919000000000'});
      final repository = SavedReportsRepository(apiClient: api);

      final preview = await repository.message('k', 7, gender: 2, open: false);
      await repository.message(
        'k',
        7,
        gender: 1,
        from: '2026-12-01',
        to: '2026-12-10',
        open: true,
      );

      expect(preview.text, 'Hello');
      expect(api.sent.first.$1, '/saved-reports/k/rows/7/message');
      expect(api.sent.first.$2, {'gender': 2, 'open': false});
      expect(api.sent.last.$2, {
        'gender': 1,
        'from': '2026-12-01',
        'to': '2026-12-10',
        'open': true,
      });
    },
  );

  test('an answer without a text is refused', () async {
    final api = _AnsweringApi(<String, dynamic>{'number': '1'});

    expect(
      SavedReportsRepository(
        apiClient: api,
      ).message('k', 7, gender: 1, open: false),
      throwsFormatException,
    );
  });

  test(
    'TC-REP-R30-01 a row carries whether it can be written to and who did',
    () {
      final rows = SavedReport.fromJson(
        _report([
          {
            'id': 1,
            'cells': ['x'],
            'message': {
              'canOpen': true,
              'openedBy': 'Coordinator',
              'openedAt': '2026-12-20T10:00:00Z',
            },
          },
          {
            'id': 2,
            'cells': ['y'],
            'message': {'canOpen': false, 'openedBy': null, 'openedAt': null},
          },
          {
            'id': 3,
            'cells': ['z'],
          },
        ]),
      ).rows;

      expect(rows[0].message?.canOpen, isTrue);
      expect(rows[0].message?.openedBy, 'Coordinator');
      expect(rows[0].message?.openedAt, '2026-12-20T10:00:00Z');
      expect(rows[1].message?.canOpen, isFalse);
      expect(rows[1].message?.openedBy, isNull);
      expect(rows[2].message, isNull);
    },
  );
}
