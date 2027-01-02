import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/connected_apps/models/connected_app.dart';
import 'package:the_strong_rope/features/connected_apps/repositories/connected_apps_repository.dart';

class _Api implements ApiClient {
  final calls = <String>[];
  Object? answer;

  Future<T> _answer<T>(String call) async {
    calls.add(call);
    return answer as T;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) {
    final path = invocation.positionalArguments.first as String;
    return switch (invocation.memberName) {
      #get => _answer<dynamic>(
        invocation.namedArguments[#queryParameters] == null
            ? 'GET $path'
            : 'GET $path ${invocation.namedArguments[#queryParameters]}',
      ),
      #post => _answer<dynamic>(
        invocation.namedArguments[#data] == null
            ? 'POST $path'
            : 'POST $path ${invocation.namedArguments[#data]}',
      ),
      #put => _answer<dynamic>('PUT $path'),
      #delete => _answer<dynamic>('DELETE $path'),
      _ => super.noSuchMethod(invocation),
    };
  }
}

/// TC-REP-R83-01 and TC-REP-R85-01 (app part): the routes and JSON of
/// docs/specs/connector/contract.md.
void main() {
  late _Api api;
  late ConnectedAppsRepository repository;

  setUp(() {
    api = _Api();
    repository = ConnectedAppsRepository(apiClient: api);
  });

  test('TC-REP-R83-01 the request, Allow and Cancel', () async {
    api.answer = <String, dynamic>{'app': 'Claude Code'};
    expect(await repository.requestingApp('r1'), (
      app: 'Claude Code',
      changes: false,
      feedback: false,
      mcqs: false,
      reports: true,
    ));
    api.answer = <String, dynamic>{'redirect': 'https://x.invalid/cb'};
    expect(await repository.allow('r1'), 'https://x.invalid/cb');
    expect(await repository.refuse('r1'), 'https://x.invalid/cb');

    expect(api.calls, [
      'GET /connected-apps/requests/r1',
      'POST /connected-apps/requests/r1/allow',
      'POST /connected-apps/requests/r1/refuse',
    ]);
  });

  test('TC-REP-R83-01 an answer without the field is an error', () async {
    api.answer = <String, dynamic>{};
    await expectLater(repository.requestingApp('r1'), throwsFormatException);
    await expectLater(repository.allow('r1'), throwsFormatException);
  });

  test('TC-REP-R181-02 changes are offered only when the server says so, and '
      'only then sent with Allow', () async {
    for (final answer in [
      <String, dynamic>{'app': 'ChatGPT'},
      <String, dynamic>{'app': 'ChatGPT', 'changes': false},
    ]) {
      api.answer = answer;
      expect((await repository.requestingApp('r1')).changes, isFalse);
    }
    api.answer = <String, dynamic>{'app': 'ChatGPT', 'changes': true};
    expect((await repository.requestingApp('r1')).changes, isTrue);

    api
      ..calls.clear()
      ..answer = <String, dynamic>{'redirect': 'https://x.invalid/cb'};
    await repository.allow('r1', changes: true);

    expect(api.calls, [
      'POST /connected-apps/requests/r1/allow {changes: true}',
    ]);
  });

  test('TC-REP-R204-02 the MCQ consent is offered only when the server says '
      'so, and sent with Allow only when asked for', () async {
    api.answer = <String, dynamic>{'app': 'ChatGPT', 'mcqs': true};
    expect((await repository.requestingApp('r1')).mcqs, isTrue);

    api
      ..calls.clear()
      ..answer = <String, dynamic>{'redirect': 'https://x.invalid/cb'};
    await repository.allow('r1', mcqs: true);

    expect(api.calls, ['POST /connected-apps/requests/r1/allow {mcqs: true}']);
  });

  test('TC-REP-R207-02 only a server that says false means a person may not '
      'open reports', () async {
    for (final (sent, reports) in [
      (<String, dynamic>{'reports': false}, false),
      (<String, dynamic>{'reports': true}, true),
      (<String, dynamic>{'reports': null}, true),
      (<String, dynamic>{'reports': 'false'}, true),
      (<String, dynamic>{}, true),
    ]) {
      api.answer = <String, dynamic>{'app': 'ChatGPT', ...sent};
      expect((await repository.requestingApp('r1')).reports, reports);
    }
  });

  test('TC-REP-R203-02 feedback is offered only when the server says so, and '
      'sent with Allow only when asked for', () async {
    api.answer = <String, dynamic>{'app': 'ChatGPT', 'feedback': false};
    expect((await repository.requestingApp('r1')).feedback, isFalse);
    api.answer = <String, dynamic>{'app': 'ChatGPT', 'feedback': true};
    expect((await repository.requestingApp('r1')).feedback, isTrue);

    api
      ..calls.clear()
      ..answer = <String, dynamic>{'redirect': 'https://x.invalid/cb'};
    await repository.allow('r1', feedback: true);
    await repository.allow('r1', changes: true, feedback: true);

    expect(api.calls, [
      'POST /connected-apps/requests/r1/allow {feedback: true}',
      'POST /connected-apps/requests/r1/allow {changes: true, feedback: true}',
    ]);
  });

  test('TC-REP-R180 reads a page of the changes made', () async {
    api.answer = <String, dynamic>{
      'changes': [
        {
          'id': 12,
          'by': 'Member 1',
          'app': 'ChatGPT',
          'madeAt': '2027-01-02T10:00:00Z',
          'lines': ['Add Member 2 (900002) to Team One as member'],
        },
      ],
      'page': 2,
      'pages': 3,
    };

    final page = await repository.changes(page: 2);

    expect(page.page, 2);
    expect(page.pages, 3);
    expect(page.hasMore, isTrue);
    final change = page.changes.single;
    expect(change.id, 12);
    expect(change.by, 'Member 1');
    expect(change.app, 'ChatGPT');
    expect(change.madeAt, DateTime.utc(2027, 1, 2, 10));
    expect(change.lines, ['Add Member 2 (900002) to Team One as member']);
    expect(api.calls, ['GET /admin/connected-changes {page: 2}']);
  });

  test('TC-REP-R180 a malformed answer is an error', () async {
    for (final answer in <Map<String, dynamic>>[
      {},
      {'changes': <dynamic>[], 'page': 1},
      {
        'changes': [
          {'id': 1},
        ],
        'page': 1,
        'pages': 1,
      },
    ]) {
      api.answer = answer;
      await expectLater(repository.changes(), throwsFormatException);
    }
  });

  test('TC-REP-R85-01 lists and ends, mine and everyone\'s', () async {
    api.answer = <String, dynamic>{
      'canConnect': true,
      'address': 'https://api.example.invalid/mcp',
      'apps': [
        {
          'id': 1,
          'app': 'Claude Code',
          'connectedAt': '2026-12-28T12:00:00Z',
          'lastUsedAt': null,
          'person': 'Member 1',
        },
      ],
    };
    final mine = await repository.mine();
    final all = await repository.everyone();
    await repository.disconnect(1);
    await repository.disconnectAny(2);

    expect(mine.canConnect, isTrue);
    expect(mine.address, 'https://api.example.invalid/mcp');
    expect(mine.apps.single.connectedAt, DateTime.utc(2026, 12, 28, 12));
    expect(mine.apps.single.lastUsedAt, isNull);
    expect(all.single.person, 'Member 1');
    expect(api.calls, [
      'GET /connected-apps',
      'GET /admin/connected-apps',
      'DELETE /connected-apps/1',
      'DELETE /admin/connected-apps/2',
    ]);
  });

  test('TC-REP-R85-01 a malformed list is an error', () {
    expect(
      () => ConnectedApps.fromJson(<String, dynamic>{'canConnect': 'yes'}),
      throwsFormatException,
    );
    expect(
      () => ConnectedApp.fromJson(<String, dynamic>{'id': 1}),
      throwsFormatException,
    );
  });

  test('TC-REP-R83-01 no log holds a redirect, a request or a name', () {
    for (final path in [
      '/connected-apps',
      '/connected-apps/requests/r1/allow',
      '/admin/connected-apps',
      '/admin/connected-changes',
    ]) {
      expect(hasPrivateBody(path), isTrue, reason: path);
    }
  });
}
