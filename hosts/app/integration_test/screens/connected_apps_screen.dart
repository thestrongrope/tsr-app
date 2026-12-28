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
  Finder get studentSwitch =>
      find.widgetWithText(SwitchListTile, 'Student attendance');
  Finder get studentConsent => find.textContaining('TSR cannot take them back');
  Finder get confirmStudents => find.widgetWithText(FilledButton, 'Allow');
  Finder get mayAskStudents => find.text('May ask about student attendance');

  bool get studentsOn => $.tester.widget<SwitchListTile>(studentSwitch).value;

  Future<void> disconnectFirst() async {
    await $(disconnectButtons.first).scrollTo().tap();
    await $(confirmDisconnect).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
  }
}
