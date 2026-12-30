import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/connect_request.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/connected_apps_screen.dart';

/// Persona journey (535, TC-REP-R83-01 and R85-01): the gents admin allows
/// Claude Code, finds it under Connected apps and disconnects it.
///
/// Needs the test stack with the connector on (`TSR_CONNECTOR_USERS`,
/// set by `tools/stack-env.sh`).
void main() {
  patrolAppTest('a gents admin allows an app and disconnects it', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final connected = ConnectedAppsScreenObject($);

    await pushRoute($, '/connect?request=${await newConnectRequest()}');
    await $(connected.bindingText).waitUntilVisible();
    await $(connected.allowButton).tap();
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
    await popRoute($);

    await openTab($, 'Me');
    await $(connected.entry).scrollTo().tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    expect(find.text('Claude Code'), findsWidgets);

    // Earlier runs may have left connections; end every one, a few at most.
    for (var i = 0; i < 10; i++) {
      if (connected.disconnectButtons.evaluate().isEmpty) break;
      await connected.disconnectFirst();
    }
    expect(connected.nothingConnected, findsOneWidget);
  });
}
