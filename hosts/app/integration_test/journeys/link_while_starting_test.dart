import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/main.dart' as app;

/// A link that reaches the app while it is still starting opens once the app
/// is ready, instead of crashing it.
///
/// iOS hands the link that launched the app over after start-up has begun
/// (Crashlytics: _WidgetsAppState._onUnknownRoute). Android goes through the
/// same Flutter path when the link reaches a running app, so this journey
/// sends the link during the loading screen. It launches the app itself:
/// patrolAppTest waits for start-up to finish, which is too late.
void main() {
  patrolTest('a link sent while the app is starting opens once it is ready', (
    $,
  ) async {
    final testErrorHandler = FlutterError.onError;
    app.main();
    await $.tester.pump();

    await $.platform.mobile.openUrl(
      'thestrongrope://app/join/patrol-no-such-class',
    );
    await $.tester.pump();

    // Proves the link came in before the router existed. If start-up ever
    // outruns the link here, this fails rather than passing for the wrong
    // reason.
    expect(
      find.byWidgetPredicate((w) => w is MaterialApp && w.routerConfig == null),
      findsOneWidget,
      reason: 'the link should arrive while the start-up screen is up',
    );

    await $.pumpAndSettle(timeout: const Duration(seconds: 60));
    FlutterError.onError = testErrorHandler;

    await $(
      AppBar,
    ).$('Join a class').waitUntilVisible(timeout: const Duration(seconds: 30));
    expect(
      $('We could not find this class. The link may be wrong.'),
      findsOneWidget,
    );
  });
}
