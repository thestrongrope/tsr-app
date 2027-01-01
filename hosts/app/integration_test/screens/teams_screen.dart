import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// Finders for HR's Teams screens and a member's My teams (issue 200).
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class TeamsScreenObject {
  const TeamsScreenObject(this.$);

  final PatrolIntegrationTester $;

  /// The Teams card on Manage, and the list's title.
  PatrolFinder get card => $(const ValueKey<String>('teams'));
  PatrolFinder get title => $(AppBar).$('Teams');

  PatrolFinder get newTeam => $(const ValueKey<String>('new-team'));
  PatrolFinder get nameField => $(const ValueKey<String>('team-name'));
  PatrolFinder get create => $('Create');

  PatrolFinder get addPerson => $(const ValueKey<String>('add-member'));
  PatrolFinder get search => $(const ValueKey<String>('person-search'));
  PatrolFinder found(String token) => $(ValueKey<String>('person-$token'));
  PatrolFinder member(String token) => $(ValueKey<String>('member-$token'));
  PatrolFinder memberMenu(String token) =>
      $(ValueKey<String>('member-menu-$token'));
  PatrolFinder get close => $(const ValueKey<String>('close-team'));

  /// The page's own list: what to scroll, not the tabs or a text field.
  Finder get page => find.byWidgetPredicate(
    (w) => w is Scrollable && w.axisDirection == AxisDirection.down,
  );

  PatrolFinder get teamsTab => $(Tab).$('Teams');
  PatrolFinder get groupsTab => $(Tab).$('Groups');
  PatrolFinder get meetingsTab => $(Tab).$('Meetings');
  PatrolFinder get chooseRhythm => $(const ValueKey<String>('choose-rhythm'));
  PatrolFinder rhythm(String label) => $(SimpleDialogOption).$(label);
  PatrolFinder get back => $(BackButton);
  PatrolFinder get newGroup => $(const ValueKey<String>('new-group'));
  PatrolFinder get saveGroup => $(const ValueKey<String>('group-form-save'));
  PatrolFinder get chooseLead => $(const ValueKey<String>('choose-lead'));
  PatrolFinder get closeGroup => $(const ValueKey<String>('close-group'));
  PatrolFinder groupPerson(String token) =>
      $(ValueKey<String>('group-person-$token'));

  /// The row on Me, and the screen behind it.
  PatrolFinder get myTeamsRow => $(const ValueKey<String>('my-teams'));
  PatrolFinder get myTeamsTitle => $(AppBar).$('My teams');
}
