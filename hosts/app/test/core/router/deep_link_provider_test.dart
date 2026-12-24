import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';

/// The pending link is cleared a moment later, so the notifier can be gone by
/// then (a closed app scope, a finished test): the clear must do nothing.
void main() {
  Future<void> afterTheDelayedClear() => Future<void>.delayed(Duration.zero);

  test('clear, then dispose before the delayed clear runs', () async {
    final notifier = PendingDeepLinkNotifier()..setPendingLink('/link/AbCd');
    notifier
      ..clear()
      ..dispose();
    await afterTheDelayedClear();
  });

  test('consume, then dispose before the delayed clear runs', () async {
    final notifier = PendingDeepLinkNotifier()..setPendingLink('/link/AbCd');
    expect(notifier.consumePendingLink(), '/link/AbCd');
    notifier.dispose();
    await afterTheDelayedClear();
  });

  test('clear empties the pending link', () async {
    final notifier = PendingDeepLinkNotifier()..setPendingLink('/link/AbCd');
    addTearDown(notifier.dispose);
    notifier.clear();
    await afterTheDelayedClear();
    expect(notifier.pendingLink, isNull);
  });
}
