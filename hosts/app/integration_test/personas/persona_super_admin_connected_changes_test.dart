import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/connected_apps_screen.dart';

/// Persona journey (535, TC-REP-R180): the super admin opens "Changes made by
/// AI apps" under Connected apps and finds that none has been made.
///
/// Needs the test stack with the connector on (`TSR_CONNECTOR_USERS`,
/// set by `tools/stack-env.sh`), where no AI app has made a change.
void main() {
  patrolAppTest('a super admin opens the changes made by AI apps', ($) async {
    await signInAs($, Persona.superAdmin);
    final connected = ConnectedAppsScreenObject($);

    await openTab($, 'Me');
    await $(connected.entry).scrollTo().tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(connected.changesEntry).scrollTo().tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    expect(connected.noChanges, findsOneWidget);
  });
}
