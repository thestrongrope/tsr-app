import 'dart:async';
import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

/// Answers every request with the same status.
class _Adapter implements HttpClientAdapter {
  _Adapter(this.status);

  final int status;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async => ResponseBody.fromString(
    jsonEncode({'detail': 'refused'}),
    status,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );

  @override
  void close({bool force = false}) {}
}

/// There is no Firebase in tests, so a fresh token can never be minted: every
/// 401 here is one the client cannot recover from.
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  setUpAll(() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
        .setMockMethodCallHandler(
          const MethodChannel('plugins.it_nomads.com/flutter_secure_storage'),
          (call) async => null,
        );
    ApiClient().initialize();
  });

  Future<int> signalsFor(int status) async {
    ApiClient().dio.httpClientAdapter = _Adapter(status);
    var signals = 0;
    final listening = ApiClient().signInLostSignals.listen((_) => signals++);
    addTearDown(listening.cancel);

    await expectLater(
      ApiClient().get<dynamic>('/reports/active-teachers'),
      throwsA(anything),
    );
    await pumpEventQueue();
    return signals;
  }

  test('a 401 that no fresh token cures announces the lost sign-in', () async {
    expect(await signalsFor(401), 1);
  });

  test('a 403 announces nothing of the kind', () async {
    expect(await signalsFor(403), 0);
  });
}
