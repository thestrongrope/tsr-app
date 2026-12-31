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

  /// The card under My reports titled [query].
  PatrolFinder card(String query) => _cards('saved-').containing($(query));

  /// The button [label] on that card.
  PatrolFinder button(String query, String label) =>
      card(query).$(TextButton).$(label);

  /// The entry of History titled [query], and a button on it.
  PatrolFinder history(String query) => _cards('history-').containing($(query));
  PatrolFinder historyButton(String query, String label) =>
      history(query).$(TextButton).$(label);

  /// On the runs page: the runs made with [search].
  PatrolFinder runsWithSearch(String search) =>
      _cards('run-').containing($(RegExp('search "${RegExp.escape(search)}"')));

  /// The one run whose card has [key].
  PatrolFinder run(Key key) => $(find.byKey(key));

  PatrolFinder _cards(String prefix) => $(
    find.byWidgetPredicate((widget) {
      final key = widget.key;
      return widget is Card &&
          key is ValueKey<String> &&
          key.value.startsWith(prefix);
    }),
  );

  PatrolFinder shortName(String name) => $('Short name: $name');

  PatrolFinder get nameField => $(AlertDialog).$(TextField);
  PatrolFinder get saveName => $(AlertDialog).$(FilledButton).$('Save');
  PatrolFinder get confirmRemove => $(AlertDialog).$(TextButton).$('Remove');

  /// The report screen's Refresh, and what a failed run says.
  PatrolFinder get refresh => $(find.byTooltip('Refresh'));
  PatrolFinder get searchBox => $(TextFormField);
  PatrolFinder get reportFailed => $('The report could not be loaded.');
}
