import '../harness/app_links.dart';
import '../harness/patrol_app.dart';
import '../harness/reviewer_session.dart';

/// The weekly teacher reminder links to https://thestrongrope.com/classes,
/// which opens the app at its Classes tab, where the pending class forms are.
///
/// See reviewer_article_link_test.dart for why the link is delivered by the
/// custom scheme: the router sees the same `/classes` either way. "Classes you
/// teach" is the Classes tab's own section subtitle; Home does not show it.
void main() {
  patrolAppTest('a signed-in teacher opens the Classes tab from its link', (
    $,
  ) async {
    await signInAsReviewer($);

    await openAppLink($, '/classes');

    await $(
      'Classes you teach',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
  });
}
