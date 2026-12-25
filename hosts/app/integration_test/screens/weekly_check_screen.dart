import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';

/// Finders for the weekly check's saved reports (458): their cards on Reports,
/// the filters, a class's figure and the rows behind it.
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class WeeklyCheckScreenObject {
  const WeeklyCheckScreenObject(this.$);

  final PatrolIntegrationTester $;

  PatrolFinder get pendingWorkCard => $('Pending work (new)');
  PatrolFinder get formsLateCard => $('Forms filled late');

  /// A screen's title, scoped to the AppBar.
  PatrolFinder title(String text) => $(AppBar).$(text);

  PatrolFinder get cityFilter =>
      $(const ValueKey('City')).$(DropdownButtonFormField<String?>);

  /// A choice in the open menu.
  PatrolFinder choice(String name) => $(DropdownMenuItem<String?>).$(name).last;

  /// The filters in force, gents of every level in one city.
  PatrolFinder inForce(String city) => $('Gents · All levels · $city');

  PatrolFinder get search => $(TextField);

  /// A figure of a class on its card (a phone shows cards): "Label: 2".
  PatrolFinder figure(String code, String label) =>
      $(Card).containing($(code)).$(RegExp('^$label: \\d+\$'));

  PatrolFinder get rowCards => $(Card);
}
