import 'package:flutter_test/flutter_test.dart';

import '../harness/connect_request.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/connected_apps_screen.dart';

/// Persona journey (535, TC-REP-R181-02): the super admin opens the Allow page,
/// reads that the app may also make changes, and allows it.
///
/// It asks the test stack for its own sign-in request, so it needs the stack
/// with the connector on (`TSR_CONNECTOR_USERS`, set by `tools/stack-env.sh`).
void main() {
  patrolAppTest('a super admin allows an app to make changes', ($) async {
    await signInAs($, Persona.superAdmin);
    final connected = ConnectedAppsScreenObject($);

    await pushRoute($, '/connect?request=${await newConnectRequest()}');
    await $(connected.bindingText).waitUntilVisible();
    await $(connected.changesText).scrollTo();
    await connected.allowAndComeBack();

    expect(find.textContaining('Going back to your AI app'), findsOneWidget);
  });
}
