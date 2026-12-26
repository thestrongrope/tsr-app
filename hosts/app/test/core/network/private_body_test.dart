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
