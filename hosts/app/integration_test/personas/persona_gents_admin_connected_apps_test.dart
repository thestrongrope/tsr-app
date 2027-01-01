import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/connect_request.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/connected_apps_screen.dart';

/// Persona journey (535, TC-REP-R83-01 and R85-01): the gents admin allows
/// Claude Code, is told nothing of changes (R181-02), finds it under Connected
/// apps and disconnects it.
///
/// Needs the test stack with the connector on (`TSR_CONNECTOR_USERS`,
/// set by `tools/stack-env.sh`).
void main() {
  patrolAppTest('a gents admin allows an app and disconnects it', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final connected = ConnectedAppsScreenObject($);

    await pushRoute($, '/connect?request=${await newConnectRequest()}');
    await $(connected.bindingText).waitUntilVisible();
    expect(connected.changesText, findsNothing);
    await connected.allowAndComeBack();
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
