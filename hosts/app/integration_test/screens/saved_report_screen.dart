import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';

/// Finders for the saved MCQ Adherence report (452): its card on Reports, the
/// report and the rows behind a figure.
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class SavedReportScreenObject {
  const SavedReportScreenObject(this.$);

  final PatrolIntegrationTester $;

  PatrolFinder get card => $('MCQ Adherence (new)');

  /// The report's title, scoped to the AppBar.
  PatrolFinder get title => $(AppBar).$('MCQ adherence');

  PatrolFinder levelChip(String level) => $(ChoiceChip).$(level);

  /// The filters in force, gents and one level.
  PatrolFinder inForce(String level) => $('Gents · $level');

  /// A class's Expected figure on its card (a phone shows cards).
  PatrolFinder expectedFigure(String code) =>
      $(Card).containing($(code)).$(RegExp(r'^Expected: \d+$'));

  /// The rows screen's title: the class code, scoped to the AppBar.
  PatrolFinder classTitle(String code) => $(AppBar).$(code);

  /// The heading of the rows behind the Expected figure.
  PatrolFinder get expectedRowsHeading => $('Expected');

  /// The MCQ name of a row behind a figure.
  PatrolFinder get rowName => $(RegExp(r'^Name: .+'));
}
