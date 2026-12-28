import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';

/// Every address fails to open, as on a phone with no app for it or on an
/// iPhone whose in-app page does not load. The plugin then throws.
void breakLinks(WidgetTester tester) {
  const channel = MethodChannel('plugins.flutter.io/url_launcher');
  final messenger = tester.binding.defaultBinaryMessenger;
  messenger.setMockMethodCallHandler(channel, (call) async {
    if (call.method == 'canLaunch') return true;
    throw PlatformException(code: 'ACTIVITY_NOT_FOUND');
  });
  addTearDown(() => messenger.setMockMethodCallHandler(channel, null));
}
