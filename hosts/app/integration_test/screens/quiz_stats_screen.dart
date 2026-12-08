import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';

/// Finders for the quiz statistics (QSTATS-R1 to R5): the entry on the Quiz
/// admin screen, the city table and the member list behind a city.
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class QuizStatsScreenObject {
  const QuizStatsScreenObject(this.$);

  final PatrolIntegrationTester $;

  /// The entry on the Quiz admin screen, under Scoreboard.
  PatrolFinder get viewStats => $(const Key('quiz-view-stats'));

  /// The statistics screen's title, scoped to the AppBar.
  PatrolFinder get title => $(AppBar).$('Quiz stats');

  /// The stats list's own `Scrollable`, named for `scrollTo`.
  PatrolFinder get list => $(const Key('quiz-stats-list')).$(Scrollable);

  PatrolFinder get onlyWinnersChip => $(FilterChip).$('Only winners');
  PatrolFinder get participantsRow => $('Participants');

  /// The city rows read "01. Mumbai, India": a rank, then the city.
  PatrolFinder cityRow(String city) =>
      $(RegExp('^\\d+\\. ${RegExp.escape(city)}\$'));

  /// The member list's title (the city), scoped to the AppBar.
  PatrolFinder memberTitle(String city) => $(AppBar).$(city);

  /// The member list's own `Scrollable`, named for `scrollTo`.
  PatrolFinder get memberList =>
      $(const Key('quiz-stats-members-list')).$(Scrollable);

  /// One "Token: N" line per member card.
  PatrolFinder get tokenLines => $(RegExp(r'^Token: \d+$'));
}
