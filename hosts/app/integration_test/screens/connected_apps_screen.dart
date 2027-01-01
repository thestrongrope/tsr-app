import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// The Allow page and Connected apps (535).
class ConnectedAppsScreenObject {
  ConnectedAppsScreenObject(this.$);

  final PatrolIntegrationTester $;

  Finder get bindingText =>
      find.textContaining('wants to connect to TSR', findRichText: true);
  Finder get changesText =>
      find.textContaining('It can also make changes as you');
  Finder get feedbackBox => find.byType(CheckboxListTile);
  Finder get allowButton => find.widgetWithText(ElevatedButton, 'Allow');
  Finder get entry => find.text('Connected apps');
  Finder get disconnectButtons => find.widgetWithText(TextButton, 'Disconnect');
  Finder get confirmDisconnect =>
      find.widgetWithText(FilledButton, 'Disconnect');
  Finder get nothingConnected => find.text('No apps are connected.');
  Finder get changesEntry => find.text('Changes made by AI apps');
  Finder get noChanges =>
      find.text('No changes have been made by an AI app yet.');

  /// Presses Allow and returns to the app.
  Future<void> allowAndComeBack() async {
    await $(allowButton).scrollTo().tap();
    // Allow hands the return address to the phone's browser: come back, once it
    // is in front (10 seconds at most), or it covers the app again. Inactive is
    // too early: the app is that while the browser is still opening.
    const behind = {AppLifecycleState.hidden, AppLifecycleState.paused};
    for (var i = 0; i < 50; i++) {
      if (behind.contains(WidgetsBinding.instance.lifecycleState)) break;
      await Future<void>.delayed(const Duration(milliseconds: 200));
    }
    await $.platform.mobile.openApp();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  }

  Future<void> disconnectFirst() async {
    await $(disconnectButtons.first).scrollTo().tap();
    await $(confirmDisconnect).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  }
}
