import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

/// Finders for the quiz winners draw (on the Quiz admin screen) and the
/// full-screen reveal it opens.
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class QuizWinnersScreenObject {
  const QuizWinnersScreenObject(this.$);

  final PatrolIntegrationTester $;

  PatrolFinder get generateDaily => $(const Key('quiz-generate-daily'));

  /// "Daily winners drawn for 1 of 2 episodes."
  PatrolFinder get drawnSummary => $(RegExp(r'^Daily winners drawn for '));

  PatrolFinder revealEpisode(int episode) =>
      $(Key('quiz-reveal-episode-$episode'));

  /// The quiz's title on the reveal, upper-cased by the screen.
  PatrolFinder get revealTitle => $(const Key('reveal-title'));
  PatrolFinder get revealHeading => $(const Key('reveal-heading'));
  PatrolFinder get revealClose => $(const Key('reveal-close'));

  PatrolFinder revealButton(int prize) => $(Key('reveal-button-$prize'));

  /// The text of each cell in one winner's row (Sr No, Token, Name, City), or
  /// an empty list when the row is not built (no such winner, or off screen).
  List<String> rowTexts(int prize, int index) => [
    for (var column = 0; column < 4; column++)
      for (final element
          in find
              .descendant(
                of: find.byKey(ValueKey('reveal-cell-$prize-$index-$column')),
                matching: find.byType(Text),
              )
              .evaluate())
        ((element.widget) as Text).data ?? '',
  ];

  /// How many winner rows a prize has built.
  int rowCount(int prize) {
    var count = 0;
    while (rowTexts(prize, count).isNotEmpty) {
      count++;
    }
    return count;
  }
}
