import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import '../harness/network_switch.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/global_search_screen.dart';
import '../screens/video_guides_screen.dart';

/// Persona journey: a teacher reaches the video guides from Home, Me and search,
/// and is offered to try again when the list cannot be fetched (#612,
/// TC-VID-R5-01, R6-01 and R9-01). No video is tapped: it opens outside the app.
void main() {
  patrolAppTest('a teacher finds the video guides', ($) async {
    await signInAs($, Persona.ladiesTeacher);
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
    await $(BackButton).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    final search = GlobalSearchScreenObject($);
    await pushRoute($, '/search');
    await search.field.enterText('class forms');
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await search.group('Video guides').scrollTo();
    await guides.classForms.scrollTo();
    await $(BackButton).tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));

    await openTab($, 'Me');
    await guides.link.scrollTo();

    final network = NetworkSwitch($)..cutRequests();
    await guides.link.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await guides.tryAgain.waitUntilVisible();
    network.restoreRequests();
    await guides.tryAgain.tap();
    await $.pumpAndSettle(timeout: const Duration(seconds: 30));
    await guides.classForms.waitUntilVisible();
  });
}
