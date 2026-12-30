import 'dart:convert';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:file_selector_platform_interface/file_selector_platform_interface.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: the banner of a quiz of our own (#199). The quiz admin is
/// refused a file that is no picture and uploads a banner; a member sees it on
/// the first screen, while answering and with the result; the admin replaces it
/// with a square one, which the member sees whole, then removes it, and the
/// member sees the title alone. Relies on db/synthetic/patrol-competition.sql.
/// The platform's file chooser is first opened and cancelled as it is, then
/// stood in for, so that the journey chooses the files.
void main() {
  patrolAppTest('a quiz banner: uploaded, seen, replaced and removed', (
    $,
  ) async {
    await ApiClient().clearTokens();
    await signInAs($, Persona.superAdmin);
    await _openEditor($);
    expect(_preview, findsNothing);
    await _chooserOpensAndCancels($);

    final chooser = _Chooser();
    FileSelectorPlatform.instance = chooser;

    // Not a picture.
    chooser.bytes = Uint8List.fromList(utf8.encode('This is not a picture.'));
    await tapKey($, 'competition-banner-choose');
    await still($, find.text('The banner must be a JPG or PNG picture.'));
    expect(_preview, findsNothing);

    // The banner, 4:1.
    chooser.bytes = await _picture(1600, 400, const Color(0xFF510D25), 'ONE');
    await tapKey($, 'competition-banner-choose');
    await _loaded($, _preview, 1600, 400);
    await still($, _preview);
    await goBack($);
    await signOut($);

    await _asMember($);
    await _openQuiz($);
    await _loaded($, _banner, 1600, 400);
    await still($, find.byKey(const Key('quiz-start')));
    await tapKey($, 'quiz-start');
    await _loaded($, _banner, 1600, 400);
    await still($, _banner);
    await answer($);
    await tapKey($, 'quiz-send');
    await still($, find.text('You scored 3 out of 3.'));
    await _loaded($, _banner, 1600, 400);
    await still($, _banner);
    await goBack($);
    await signOut($);

    // Replaced by a square one, shown whole.
    await _asAdmin($);
    await _openEditor($);
    await _loaded($, _preview, 1600, 400);
    chooser.bytes = await _picture(800, 800, const Color(0xFF14532D), 'TWO');
    await tapKey($, 'competition-banner-choose');
    await _loaded($, _preview, 800, 800);
    await still($, _preview);
    await goBack($);
    await signOut($);

    await _asMember($);
    await _openQuiz($);
    await _loaded($, _banner, 800, 800);
    await still($, _banner);
    await goBack($);
    await signOut($);

    // Removed.
    await _asAdmin($);
    await _openEditor($);
    await tapKey($, 'competition-banner-remove');
    expect(_preview, findsNothing);
    await still($, find.byKey(const Key('competition-banner-choose')));
    await goBack($);
    await signOut($);

    await _asMember($);
    await _openQuiz($);
    expect(_banner, findsNothing);
    await still($, find.text('You scored 3 out of 3.'));
    expect(find.text(_title), findsOneWidget);
  });
}

const _title = 'Patrol banner quiz';
final _preview = find.byKey(const Key('competition-banner-preview'));
final _banner = find.byKey(const Key('quiz-banner-picture'));

class _Chooser extends FileSelectorPlatform {
  Uint8List? bytes;

  @override
  Future<XFile?> openFile({
    List<XTypeGroup>? acceptedTypeGroups,
    String? initialDirectory,
    String? confirmButtonText,
  }) async => XFile.fromData(bytes!);
}

/// The phone's own file chooser comes up from the button, and Cancel leaves
/// the quiz as it was.
Future<void> _chooserOpensAndCancels(PatrolIntegrationTester $) async {
  await show($, find.byKey(const Key('competition-banner-choose')));
  await $.tester.tap(find.byKey(const Key('competition-banner-choose')));
  await Future<void>.delayed(const Duration(seconds: 5));
  await $.platformAutomator.mobile.tap(
    Selector(text: 'Cancel'),
    timeout: const Duration(seconds: 20),
  );
  await settle($);
  expect(_preview, findsNothing);
  // The banner's button and the winners frame's.
  expect(find.text('Choose picture'), findsNWidgets(2));
}

Future<void> _openEditor(PatrolIntegrationTester $) async {
  await openQuizAdmin($);
  await openQuiz($, _title);
  await show($, find.byKey(const Key('competition-banner-choose')));
}

Future<void> _asAdmin(PatrolIntegrationTester $) =>
    signInAs($, Persona.superAdmin);

Future<void> _asMember(PatrolIntegrationTester $) =>
    signInAs($, Persona.member);

Future<void> _openQuiz(PatrolIntegrationTester $) async {
  await openTab($, 'Home');
  await refreshHome($);
  await show($, find.text(_title));
  await $(_title).tap();
  await settle($);
}

/// Waits until the picture under [finder] has arrived, at this size.
Future<void> _loaded(
  PatrolIntegrationTester $,
  Finder finder,
  int width,
  int height,
) async {
  final raw = find.descendant(of: finder, matching: find.byType(RawImage));
  for (var i = 0; i < 60; i++) {
    await $.tester.pump(const Duration(milliseconds: 500));
    if (raw.evaluate().isEmpty) continue;
    final image = $.tester.widget<RawImage>(raw).image;
    if (image != null && image.width == width && image.height == height) return;
  }
  fail('No picture of $width x $height arrived.');
}

/// An invented banner: a colour, a light frame (a cut picture would lose a
/// side of it) and a word.
Future<Uint8List> _picture(
  int width,
  int height,
  Color colour,
  String word,
) async {
  final recorder = ui.PictureRecorder();
  final canvas = Canvas(recorder);
  final size = Size(width.toDouble(), height.toDouble());
  canvas.drawRect(Offset.zero & size, Paint()..color = colour);
  canvas.drawRect(
    (Offset.zero & size).deflate(20),
    Paint()
      ..color = const Color(0xFFFFD89B)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 16,
  );
  final text = TextPainter(
    text: TextSpan(
      text: 'BANNER $word',
      style: const TextStyle(color: Color(0xFFFFFFFF), fontSize: 110),
    ),
    textDirection: TextDirection.ltr,
  )..layout(maxWidth: size.width);
  text.paint(canvas, size.center(Offset(-text.width / 2, -text.height / 2)));
  final image = await recorder.endRecording().toImage(width, height);
  final data = await image.toByteData(format: ui.ImageByteFormat.png);
  return data!.buffer.asUint8List();
}
