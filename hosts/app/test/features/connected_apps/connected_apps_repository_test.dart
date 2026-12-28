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
      #get => _answer<dynamic>('GET $path'),
      #post => _answer<dynamic>('POST $path'),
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
    expect(await repository.requestingApp('r1'), 'Claude Code');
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

  Map<String, dynamic> answer({Object? students, Object? allowed}) => {
    'canConnect': true,
    'address': 'https://api.example.invalid/mcp',
    'students': ?students,
    'apps': [
      {
        'id': 1,
        'app': 'Claude Code',
        'connectedAt': '2026-12-28T12:00:00Z',
        'studentsAllowed': ?allowed,
      },
    ],
  };

  test('TC-REP-R118-01 reads whether students may be allowed and are', () {
    final mine = ConnectedApps.fromJson(answer(students: true, allowed: true));

    expect(mine.students, isTrue);
    expect(mine.apps.single.studentsAllowed, isTrue);
  });

  test('TC-REP-R118-01 an older server without the fields means no', () {
    final mine = ConnectedApps.fromJson(answer());

    expect(mine.students, isFalse);
    expect(mine.apps.single.studentsAllowed, isFalse);
  });

  test('TC-REP-R118-01 a field that is not a yes or no is an error', () {
    expect(
      () => ConnectedApps.fromJson(answer(students: 'yes')),
      throwsFormatException,
    );
    expect(
      () => ConnectedApps.fromJson(answer(allowed: 1)),
      throwsFormatException,
    );
  });

  test('TC-REP-R118-02 allows and stops one connection', () async {
    await repository.allowStudents(3);
    await repository.stopStudents(3);

    expect(api.calls, [
      'PUT /connected-apps/3/students',
      'DELETE /connected-apps/3/students',
    ]);
  });

  test('TC-REP-R83-01 no log holds a redirect, a request or a name', () {
    for (final path in [
      '/connected-apps',
      '/connected-apps/requests/r1/allow',
      '/admin/connected-apps',
    ]) {
      expect(hasPrivateBody(path), isTrue, reason: path);
    }
  });
}
