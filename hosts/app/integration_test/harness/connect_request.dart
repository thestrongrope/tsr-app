import 'dart:io';

import 'package:the_strong_rope/core/constants/app_constants.dart';

/// Asks the test stack to connect Claude Code, as the app itself would, and
/// answers the request id of the Allow page it sends the browser to.
Future<String> newConnectRequest() async {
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
