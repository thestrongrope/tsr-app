import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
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

  /// A share of a class on its card: "Label: 75%".
  PatrolFinder share(String code, String label) => $(
    Card,
  ).containing($(code)).$(RegExp('^${RegExp.escape(label)}: \\d+%\$'));

  /// A class's result in the week on show; its card starts with the code.
  PatrolFinder weekResult(String code, String result) =>
      $(Card).containing($(RegExp('^$code · '))).$(Chip).$(result);

  PatrolFinder get previousWeek => $(find.byTooltip('Previous week'));

  PatrolFinder get rowCards => $(Card);

  /// A class's "Message" button on its card.
  PatrolFinder messageButton(String code) =>
      $(Card).containing($(code)).$(OutlinedButton).containing($('Message'));

  /// The message's dialog, by its heading.
  PatrolFinder get messageHeading => $('Message the teacher');

  /// The text shown, found by its "Class Number" line.
  PatrolFinder messageText(String code) =>
      $(AlertDialog).$(RegExp('Class Number: $code'));

  /// Shown, never tapped: it would open WhatsApp.
  PatrolFinder get openWhatsApp => $('Open WhatsApp');

  PatrolFinder get cancel => $(AlertDialog).$('Cancel');
}
