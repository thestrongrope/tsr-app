import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/widgets/app_surface_card.dart';

/// Finders for the staff Parent-Child Links screen (GRD-R20, GRD-R21): the
/// Manage card, the token filter, the link cards and the revoke dialog.
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class ParentLinksScreenObject {
  const ParentLinksScreenObject(this.$);

  final PatrolIntegrationTester $;

  /// The card on Manage; the screen it opens carries different words in the
  /// AppBar, so there is nothing to confuse it with.
  PatrolFinder get card => $('Parent links');

  /// The screen's title, scoped to the AppBar.
  PatrolFinder get title => $(AppBar).$('Parent-Child Links');

  /// The list's own `Scrollable`, named for `scrollTo`: the Manage screen and
  /// this one each have only one, but a name keeps a later tab from stealing it.
  PatrolFinder get list => $(const Key('parent-links-list')).$(Scrollable);

  PatrolFinder get tokenField => $(TextField);
  PatrolFinder get filterButton => $(FilledButton).$('Filter');
  PatrolFinder get clearButton => $('Clear');

  /// A link card by the child's name on it.
  PatrolFinder cardOf(String childName) =>
      $(AppSurfaceCard).containing(childName);

  /// The status marks and the Revoke buttons currently on the list.
  PatrolFinder get activeMark => $('active');
  PatrolFinder get revokedMark => $('revoked');
  PatrolFinder get revokeButtons => $(OutlinedButton).$('Revoke');

  /// The confirmation dialog's own Revoke button.
  PatrolFinder get confirmRevoke => $(AlertDialog).$('Revoke');
  PatrolFinder get revokedMessage => $('Link successfully revoked.');
}
