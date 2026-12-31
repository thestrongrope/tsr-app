import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

/// Answers every request with [status] and a body that holds "vexillum".
class _Answering implements HttpClientAdapter {
  _Answering(this.status);

  final int status;

  @override
  Future<ResponseBody> fetch(RequestOptions options, _, _) async =>
      ResponseBody.fromString('{"text":"vexillum answer"}', status);

  @override
  void close({bool force = false}) {}
}

/// The debug log of one POST to [path] that sends "vexillum".
Future<String> _logOf(String path, int status) async {
  final lines = <String>[];
  final dio = Dio(BaseOptions(baseUrl: 'https://api.invalid'))
    ..httpClientAdapter = _Answering(status)
    ..interceptors.add(
      PrivacySafeLogInterceptor(
        requestBody: true,
        responseBody: true,
        logPrint: (line) => lines.add('$line'),
      ),
    );
  try {
    await dio.post<String>(
      path,
      data: {'text': 'vexillum sent'},
      queryParameters: {'q': 'vexillum name'},
    );
  } on DioException {
    // The failed case: what matters is the log.
  }
  return lines.join('\n');
}

// Bodies with a credential or member data stay out of the debug log.
void main() {
  test('TC-FEEDBACK-Q10-02 feedback is never logged: sent, answered or '
      'refused', () async {
    for (final status in [200, 409]) {
      for (final path in [
        '/admin/feedback',
        '/admin/feedback/members',
        '/admin/feedback/7/handle',
        '/feedback',
        '/user/notifications',
      ]) {
        expect(await _logOf(path, status), isEmpty, reason: '$path $status');
      }
      final other = await _logOf('/classes', status);
      expect(other, contains('vexillum sent'));
      expect(other, contains('vexillum answer'));
      expect(other, contains('q=vexillum'));
    }
    expect(hasPrivateBody('/admin/feedbackx'), isFalse);
  });

  test('the registration lists and their files are never logged', () {
    for (final path in [
      '/reports/registrations',
      '/reports/registrations/newly-registered',
      '/reports/registrations/removed',
      '/reports/registrations/removed/download',
    ]) {
      expect(hasPrivateBody(path), isTrue, reason: path);
    }
    expect(hasPrivateBody('/reports/this-week'), isFalse);
  });

  test('TC-REP-R168-03 the history, which holds typed searches, is never '
      'logged', () {
    expect(hasPrivateBody('/report-history'), isTrue);
    expect(hasPrivateBody('/report-history/made-1'), isTrue);
    expect(hasPrivateBody('/report-history/made-1/runs/4'), isTrue);
  });

  test(
    'TC-REP-R28-02 a message answer, which holds a number, is never logged',
    () {
      expect(
        hasPrivateBody('/saved-reports/forms-late/rows/7/message'),
        isTrue,
      );
      expect(hasPrivateBody('/saved-reports/forms-late/rows/7'), isFalse);
      expect(hasPrivateBody('/saved-reports/forms-late'), isFalse);
    },
  );
}
