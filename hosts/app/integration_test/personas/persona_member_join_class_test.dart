import '../harness/app_links.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';

/// Persona journey: a member finishes joining a class inside the app.
///
/// The extra seed db/synthetic/patrol-join-class.sql adds one open gents class,
/// JIN1, with the join link `jn1patrol`; the persona member (gents, enrolled
/// only in AYD1) is not in it. The journey, as the persona member:
///   - signed in, opens the join link: sees "Join this class";
///   - taps it: is told "Successfully joined the class!";
///   - goes on to the Classes tab: sees JIN1 in the class list.
///
/// Needs the persona fixture and the join seed (tools/patrol-lane.sh
/// reset-personas loads both); run it through tools/patrol-lane.sh
/// run-personas. A second run without a reset is told "You are already
/// enrolled in this class" instead, so each journey starts from a reset.
///
/// Assertions are Patrol waits or a thrown `StateError`, never `expect`: a
/// failing `expect` inside a Patrol test hangs until the watchdog without
/// reporting its reason.
const _linkCode = 'jn1patrol';
const _classCode = 'JIN1';

void main() {
  patrolAppTest('a member joins a class from its link and sees it in their '
      'classes', ($) async {
    await signInAs($, Persona.member);

    await openAppLink($, '/join/$_linkCode');
    await $(
      'Join this class',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));
    if ($('Continue in the browser').exists) {
      throw StateError('the join screen still hands over to the browser');
    }

    await $('Join this class').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(
      'Successfully joined the class!',
    ).waitUntilVisible(timeout: const Duration(seconds: 30));

    await $('Go to Classes').tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await $(_classCode).scrollTo();
    await $(_classCode).waitUntilVisible(timeout: const Duration(seconds: 30));
  });
}
