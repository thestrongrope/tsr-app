import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// Finders for making a report (526): the form, and the maker's actions on the
/// report. Finders only, no assertions; see [LoginScreenObject] for why.
class ReportMakeScreenObject {
  const ReportMakeScreenObject(this.$);

  final PatrolIntegrationTester $;

  PatrolFinder get makeButton => $('Make a report');
  PatrolFinder get titleField => $(TextField).containing('Title');
  PatrolFinder column(String label) => $(FilterChip).$(label);
  PatrolFinder get previewButton => $(OutlinedButton).$('Preview');
  PatrolFinder get saveButton => $(FilledButton).$('Save');
  PatrolFinder get previewHeading => $(RegExp('^Only the classes you may see'));

  /// The title of the report on screen, scoped to the AppBar.
  PatrolFinder reportTitle(String title) => $(AppBar).$(title);

  /// The report's card on Reports.
  PatrolFinder card(String title) => $(ListTile).$(title);

  PatrolFinder get more => $(find.byTooltip('More'));
  PatrolFinder menu(String label) => $(label);

  /// The button of the question an action asks first.
  PatrolFinder confirm(String label) => $(TextButton).$(label);
}
