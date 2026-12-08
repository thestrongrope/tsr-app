import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';

/// A repository whose server is whatever the test says it is.
class _ScriptedRepository extends ClassesRepository {
  Object? next;
  Map<String, dynamic>? sent;

  @override
  Future<Map<String, dynamic>> postJoinJson(Map<String, dynamic> body) async {
    sent = body;
    final result = next;
    if (result is ApiException) throw result;
    return result as Map<String, dynamic>;
  }
}

/// `POST /classes/join`: the code goes in the body as `link`; the answer's
/// message reaches the caller; a refusal is not swallowed.
void main() {
  test('joinClass sends the code as link and reads the answer', () async {
    final repository = _ScriptedRepository()
      ..next = {
        'success': true,
        'message': 'Successfully joined the class!',
        'classId': 7,
        'className': 'Aqaed',
      };
    final result = await repository.joinClass('AbCd123456');
    expect(repository.sent, {'link': 'AbCd123456'});
    expect(result.success, isTrue);
    expect(result.message, 'Successfully joined the class!');
  });

  test('joinClass reads success false for already enrolled', () async {
    final repository = _ScriptedRepository()
      ..next = {
        'success': false,
        'message': 'You are already enrolled in this class',
      };
    final result = await repository.joinClass('x');
    expect(result.success, isFalse);
    expect(result.message, 'You are already enrolled in this class');
  });

  test('joinClass lets a refusal through', () async {
    final repository = _ScriptedRepository()
      ..next = const ApiException('Invalid class link', 404);
    expect(
      repository.joinClass('x'),
      throwsA(isA<ApiException>().having((e) => e.statusCode, 'status', 404)),
    );
  });
}
