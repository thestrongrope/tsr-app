import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// The Allow page and Connected apps (535).
class ConnectedAppsScreenObject {
  ConnectedAppsScreenObject(this.$);

  final PatrolIntegrationTester $;

  Finder get bindingText =>
      find.textContaining('wants to connect to TSR', findRichText: true);
  Finder get allowButton => find.widgetWithText(ElevatedButton, 'Allow');
  Finder get entry => find.text('Connected apps');
  Finder get disconnectButtons => find.widgetWithText(TextButton, 'Disconnect');
  Finder get confirmDisconnect =>
      find.widgetWithText(FilledButton, 'Disconnect');
  Finder get nothingConnected => find.text('No apps are connected.');
  Finder get changesEntry => find.text('Changes made by AI apps');
  Finder get noChanges =>
      find.text('No changes have been made by an AI app yet.');
  Future<void> disconnectFirst() async {
    await $(disconnectButtons.first).scrollTo().tap();
    await $(confirmDisconnect).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  }
}
