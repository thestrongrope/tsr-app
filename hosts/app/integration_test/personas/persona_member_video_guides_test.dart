import 'package:flutter_test/flutter_test.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/global_search_screen.dart';
import '../screens/video_guides_screen.dart';

/// Persona journey: a member who teaches and manages nothing sees no video
/// guide on Home, Me or in search (#612, TC-VID-R5-01 and R6-01).
void main() {
  patrolAppTest('a plain member sees no video guides', ($) async {
    await signInAs($, Persona.member);
    await refreshHome($);
    final guides = VideoGuidesScreenObject($);

    // An absence means something only once My Classes has drawn.
    await $('AYD1').scrollTo();
    expect(guides.link, findsNothing);

    await openTab($, 'Me');
    await $('Donate').scrollTo();
    expect(guides.link, findsNothing);

    final search = GlobalSearchScreenObject($);
    await pushRoute($, '/search');
    await search.field.enterText('class forms');
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    expect(search.group('Video guides'), findsNothing);
    expect(guides.classForms, findsNothing);
  });
}
