import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// Finders for My queries (535) and its short name dialog. Finders only, no
/// assertions; see [LoginScreenObject] for why.
class MyQueriesScreenObject {
  const MyQueriesScreenObject(this.$);

  final PatrolIntegrationTester $;

  PatrolFinder get openButton => $(OutlinedButton).$('My queries');

  /// The page's title, scoped to the AppBar.
  PatrolFinder get title => $(AppBar).$('My queries');

  /// The card of the query titled [query].
  PatrolFinder card(String query) => $(Card).containing($(query));

  /// The button [label] on that card.
  PatrolFinder button(String query, String label) =>
      card(query).$(TextButton).$(label);

  PatrolFinder shortName(String name) => $('Short name: $name');

  PatrolFinder get nameField => $(AlertDialog).$(TextField);
  PatrolFinder get saveName => $(AlertDialog).$(FilledButton).$('Save');
  PatrolFinder get confirmRemove => $(AlertDialog).$(TextButton).$('Remove');

  /// The report screen's Refresh, and what a failed run says.
  PatrolFinder get refresh => $(find.byTooltip('Refresh'));
  PatrolFinder get reportFailed => $('The report could not be loaded.');
}
