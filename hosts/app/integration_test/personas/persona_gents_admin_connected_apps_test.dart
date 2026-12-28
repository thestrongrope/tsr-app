import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/connected_apps_screen.dart';

/// Asks the test stack to connect Claude Code, as the app itself would, and
/// answers the request id of the Allow page it sends the browser to.
Future<String> _newRequest() async {
  final authorize = Uri.parse('${AppConstants.baseUrl}/oauth/authorize')
      .replace(
        queryParameters: {
          'response_type': 'code',
          'client_id': 'https://claude.ai/oauth/claude-code-client-metadata',
          'redirect_uri': 'http://localhost:8765/callback',
          // The S256 challenge of RFC 7636's example verifier.
          'code_challenge': 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM',
          'code_challenge_method': 'S256',
          'state': 'patrol',
          'scope': 'reports',
        },
      );
  const limit = Duration(seconds: 30);
  final client = HttpClient()..connectionTimeout = limit;
  try {
    final request = await client.getUrl(authorize).timeout(limit);
    request.followRedirects = false;
    final response = await request.close().timeout(limit);
    await response.drain<void>().timeout(limit);
    final location = response.headers.value(HttpHeaders.locationHeader);
    // <web>/#/connect?request=<id>: the route is in the fragment.
    final id = location == null
        ? null
        : Uri.parse(Uri.parse(location).fragment).queryParameters['request'];
    if (id == null) {
      throw StateError(
        'no Allow page for the request (status ${response.statusCode}); is '
        'TSR_CONNECTOR_APPS set to claude-code on this stack?',
      );
    }
    return id;
  } finally {
    client.close(force: true);
  }
}

/// Persona journey (535, TC-REP-R83-01 and R85-01): the gents admin allows
/// Claude Code, finds it under Connected apps and disconnects it.
///
/// Needs the test stack with the connector on (`TSR_CONNECTOR_APPS` holding
/// `claude-code`).
void main() {
  patrolAppTest('a gents admin allows an app and disconnects it', ($) async {
    await signInAs($, Persona.gentsAdmin);
    final connected = ConnectedAppsScreenObject($);

    await pushRoute($, '/connect?request=${await _newRequest()}');
    await $(connected.bindingText).waitUntilVisible();
    await $(connected.allowButton).tap();
    // Allow hands the return address to the phone's browser: come back.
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
