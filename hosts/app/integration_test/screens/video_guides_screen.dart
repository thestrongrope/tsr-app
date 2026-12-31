import 'package:flutter/material.dart';
import 'package:patrol/patrol.dart';

/// Finders for the Video guides page and the links to it (#612). The videos
/// open outside the app, so journeys only look at them.
///
/// Finders only, no assertions; see [LoginScreenObject] for why.
class VideoGuidesScreenObject {
  const VideoGuidesScreenObject(this.$);

  final PatrolIntegrationTester $;

  /// The button on Home, and the row on Me.
  PatrolFinder get link => $('Video guides');
  PatrolFinder get title => $(AppBar).$('Video guides');
  PatrolFinder get classForms => $('How to fill class forms');
  PatrolFinder get mcqs => $('How to conduct MCQs');
  PatrolFinder get classAdminTour => $('Class admin tour');
  PatrolFinder get tryAgain => $('Try again');
}
