import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/video_guides_screen.dart';

/// Persona journey: a CC admin, whose guides come from the role and not from a
/// class of their own, finds the guides from Home (#612, TC-VID-R6-01).
void main() {
  patrolAppTest('a CC admin finds the video guides', ($) async {
    await signInAs($, Persona.coordinator);
    await refreshHome($);
    final guides = VideoGuidesScreenObject($);

    await guides.link.scrollTo();
    expect(guides.link, findsOneWidget);
    await guides.link.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await guides.title.waitUntilVisible();
    await guides.classForms.waitUntilVisible();
    await guides.mcqs.waitUntilVisible();
    await guides.classAdminTour.waitUntilVisible();
  });
}
