import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/connect_request.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/connected_apps_screen.dart';

/// Persona journey (535, REP-R118): the super admin allows Claude Code, allows
/// it student attendance after reading what is shared, switches that off again
/// and disconnects.
///
/// Needs the test stack with the connector on (`TSR_CONNECTOR_APPS` holding
/// `claude-code`, `TSR_CONNECTOR_URL`, `TSR_CONNECTOR_WEB_URL`,
/// `TSR_CONNECTOR_USERS=all`) and `TSR_CONNECTOR_STUDENTS=on`.
void main() {
  patrolAppTest('a super admin allows an app student attendance', ($) async {
    await signInAs($, Persona.superAdmin);
    final connected = ConnectedAppsScreenObject($);
    const limit = Duration(seconds: 30);

    await pushRoute($, '/connect?request=${await newConnectRequest()}');
    await $(connected.bindingText).waitUntilVisible();
    await $(connected.allowButton).tap();
    // Allow hands the return address to the phone's browser: come back.
    await $.platform.mobile.openApp();
    await $.pumpAndSettle(timeout: limit);
    await popRoute($);

    await openTab($, 'Me');
    await $(connected.entry).scrollTo().tap();
    await $.pumpAndSettle(timeout: limit);

    await $(connected.studentSwitch).scrollTo();
    expect(connected.studentsOn, isFalse);
    await $(connected.studentSwitch).tap();
    await $(connected.studentConsent).waitUntilVisible();
    await $(connected.confirmStudents).tap();
    await $.pumpAndSettle(timeout: limit);
    expect(connected.studentsOn, isTrue);
    await $(connected.mayAskStudents).scrollTo();

    await $(
      connected.studentSwitch,
    ).scrollTo(scrollDirection: AxisDirection.up);
    await $(connected.studentSwitch).tap();
    await $.pumpAndSettle(timeout: limit);
    expect(connected.studentsOn, isFalse);
    expect(connected.mayAskStudents, findsNothing);

    // Earlier runs may have left connections; end every one, a few at most.
    for (var i = 0; i < 10; i++) {
      if (connected.disconnectButtons.evaluate().isEmpty) break;
      await connected.disconnectFirst();
    }
    expect(connected.nothingConnected, findsOneWidget);
  });
}
