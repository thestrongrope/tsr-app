import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/admin_surface_screen.dart';
import '../screens/parent_links_screen.dart';

/// Persona journey: the super admin lists parent links, filters them by a
/// member's token and revokes an active one (GRD-R20, GRD-R21), the mobile
/// counterpart of the web's Parent-Child Links page.
///
/// Relies on db/synthetic/patrol-parent-links.sql, which tools/patrol-lane.sh
/// reset-personas loads: two links of the invented child "Persona Ladies
/// Teacher", one active (the parent is Persona Finance) and one already revoked.
/// Writes only to that fixture, and the runner resets it before every journey.
///
/// The child's token is read from the card on the unfiltered list, so no token
/// is plumbed in from the runner.
const _child = 'Persona Ladies Teacher';
final _tokenLine = RegExp(r'^Token: (\d+) \| Gender: Gents$');

void main() {
  patrolAppTest('super admin filters parent links and revokes an active one', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    final admin = AdminSurfaceScreenObject($);
    final links = ParentLinksScreenObject($);
    await refreshHome($);

    await admin.manageTab.waitUntilVisible();
    await admin.manageTab.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await links.card.scrollTo();
    await links.card.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await links.title.waitUntilVisible();

    // The unfiltered list holds the fixture's child: read the token off it.
    await links.cardOf(_child).scrollTo(view: links.list);
    final token = _tokenOf($, links.cardOf(_child).first);

    await links.tokenField.enterText(token);
    // Not pumpAndSettle while the field has focus: on iOS its cursor never
    // stops animating. The Filter button drops the focus.
    await links.filterButton.waitUntilVisible();
    await links.filterButton.tap();
    await links.clearButton.waitUntilVisible(
      timeout: const Duration(seconds: 30),
    );
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    // Exactly the fixture's two links of that child: one active, one revoked.
    await links.activeMark.waitUntilVisible();
    expect($(_child).evaluate().length, 2);
    expect(links.revokedMark.evaluate().length, 1);
    expect(links.revokeButtons.evaluate().length, 1);

    // The active link's card can end below the visible list on a short screen.
    await links.revokeButtons.scrollTo(view: links.list);
    await links.revokeButtons.tap();
    await links.confirmRevoke.waitUntilVisible();
    await links.confirmRevoke.tap();

    await links.revokedMessage.waitUntilExists(
      timeout: const Duration(seconds: 30),
    );
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await waitUntilGone($, 'active');
    expect(links.revokedMark.evaluate().length, 2);
    expect(
      links.revokeButtons,
      findsNothing,
      reason: 'a revoked link offers no Revoke',
    );
  });
}

/// The token in the "Token: N | Gender: Gents" line of [card].
String _tokenOf(PatrolIntegrationTester $, PatrolFinder card) {
  final texts = $.tester.widgetList<Text>(
    find.descendant(of: card, matching: find.byType(Text)),
  );
  for (final text in texts) {
    final match = _tokenLine.firstMatch(text.data ?? '');
    if (match != null) return match.group(1)!;
  }
  throw StateError('no token line on the $_child card');
}
