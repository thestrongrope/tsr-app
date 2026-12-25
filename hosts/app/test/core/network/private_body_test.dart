import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

// Response bodies with a credential or member data stay out of the debug log.
void main() {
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
}
