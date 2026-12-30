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

/// Persona journey: quiz themes (#199). The quiz admin makes a theme with both
/// pictures and rules text and picks it for a quiz that has a banner of its own,
/// saying yes to the replacement; a member sees the theme's banner and rules,
/// and the winners are revealed in its frame. The theme is then changed, which
/// leaves the quiz as it is until it is picked again, and removed, which leaves
/// the quiz too. Relies on db/synthetic/patrol-competition.sql. The platform's
/// file chooser is stood in for, so that the journey chooses the files.
void main() {
  patrolAppTest('a quiz theme: made, picked, changed and removed', ($) async {
    await ApiClient().clearTokens();
    final chooser = _Chooser();
    FileSelectorPlatform.instance = chooser;
    await signInAs($, Persona.superAdmin);

    // The theme.
    await openQuizAdmin($);
    await tapKey($, 'competition-themes');
    await tapKey($, 'theme-new');
    await typeInto($, 'theme-name', _theme);
    await typeInto($, 'theme-rules', _rules);
    await tapKey($, 'theme-save');
    chooser.bytes = await _picture(1600, 400, _maroon, 'THEME BANNER');
    await tapKey($, 'theme-banner-choose');
    await _loaded($, _preview('theme-banner'), 1600, 400);
    await still($, _preview('theme-banner'));
    chooser.bytes = await _picture(1920, 1080, _green, 'THEME FRAME');
    await tapKey($, 'theme-frame-choose');
    await _loaded($, _preview('theme-frame'), 1920, 1080);
    await still($, _preview('theme-frame'));
    await goBack($);
    await still($, find.text(_theme));
    await goBack($);

    // A quiz with a banner of its own picks it, and is asked first.
    await openQuiz($, _title);
    chooser.bytes = await _picture(1200, 300, _blue, 'OWN BANNER');
    await tapKey($, 'competition-banner-choose');
    await _loaded($, _preview('competition-banner'), 1200, 300);
    await still($, _preview('competition-banner'));
    await _pick($);
    await still($, find.textContaining('with those of $_theme?'));
    await tapKey($, 'competition-confirm');
    await _loaded($, _preview('competition-banner'), 1600, 400);
    await _loaded($, _preview('competition-frame'), 1920, 1080);
    await still($, find.byKey(const Key('competition-theme')));
    await still($, _preview('competition-banner'));
    await still($, _preview('competition-frame'));
    await show($, find.byKey(const Key('competition-rules-text')));
    expect(fieldText($, 'competition-rules-text'), _rules);
    await still($, find.byKey(const Key('competition-rules-text')));
    await goBack($);
    await signOut($);

    // The member's rules and quiz.
    await signInAs($, Persona.member);
    await openTab($, 'Home');
    await pushRoute($, '/quiz/9030/rules');
    await _loaded($, _banner, 1600, 400);
    await still($, _banner);
    await still($, find.textContaining(_rules));
    await goBack($);
    await refreshHome($);
    await show($, find.text(_title));
    await $(_title).tap();
    await settle($);
    await _loaded($, _banner, 1600, 400);
    await still($, find.byKey(const Key('quiz-start')));
    await tapKey($, 'quiz-start');
    await answer($);
    await tapKey($, 'quiz-send');
    await still($, find.text('You scored 3 out of 3.'));
    await goBack($);
    await signOut($);

    // The winners, in the theme's frame.
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await openQuiz($, _title);
    await tapKey($, 'competition-run');
    await tapKey($, 'run-close');
    await tapKey($, 'run-confirm');
    await tapKey($, 'run-draw');
    await still($, find.text('First: 1 of 1 drawn'));
    await tapKey($, 'run-show');
    // The quiz's own frame, over the app's (which is the same size).
    await _loaded($, _revealFrame, 1920, 1080);
    await reveal($, 1);
    await tapKey($, 'reveal-close');
    await goBack($);
    await goBack($);

    // The theme changes; the quiz does not.
    await tapKey($, 'competition-themes');
    await $(_theme).tap();
    await settle($);
    await typeInto($, 'theme-rules', _newRules);
    await tapKey($, 'theme-save');
    chooser.bytes = await _picture(800, 200, _blue, 'CHANGED BANNER');
    await tapKey($, 'theme-banner-choose');
    await _loaded($, _preview('theme-banner'), 800, 200);
    await still($, _preview('theme-banner'));
    await goBack($);
    await goBack($);
    await openQuiz($, _title);
    await show($, find.byKey(const Key('competition-banner-preview')));
    await _loaded($, _preview('competition-banner'), 1600, 400);
    await still($, _preview('competition-banner'));
    expect(fieldText($, 'competition-rules-text'), _rules);

    // Picked again, it does.
    await _pick($);
    await tapKey($, 'competition-confirm');
    await _loaded($, _preview('competition-banner'), 800, 200);
    await still($, _preview('competition-banner'));
    await show($, find.byKey(const Key('competition-rules-text')));
    expect(fieldText($, 'competition-rules-text'), _newRules);
    await goBack($);

    // Removed; the quiz stays.
    await tapKey($, 'competition-themes');
    await $(_theme).tap();
    await settle($);
    await tapKey($, 'theme-remove');
    await still(
      $,
      find.text('Quizzes that already use this theme stay as they are.'),
    );
    await tapKey($, 'competition-confirm');
    expect(find.text(_theme), findsNothing);
    await goBack($);
    await openQuiz($, _title);
    await show($, find.byKey(const Key('competition-banner-preview')));
    await _loaded($, _preview('competition-banner'), 800, 200);
    await _loaded($, _preview('competition-frame'), 1920, 1080);
    await still($, find.byKey(const Key('competition-theme')));
    await still($, _preview('competition-banner'));
    expect(fieldText($, 'competition-rules-text'), _newRules);
  });
}

const _title = 'Patrol themed quiz';
const _theme = 'Patrol Kull-e-Iman';
const _rules = 'One answer each, so read with care.';
const _newRules = 'New words for the next quiz.';
const _maroon = Color(0xFF510D25);
const _green = Color(0xFF14532D);
const _blue = Color(0xFF1E3A8A);

final _banner = find.byKey(const Key('quiz-banner-picture'));

final _revealFrame = find.byWidgetPredicate(
  (widget) =>
      widget is Image &&
      widget.image is NetworkImage &&
      (widget.image as NetworkImage).url.contains('/pictures/frame/'),
);

Finder _preview(String prefix) => find.byKey(Key('$prefix-preview'));

class _Chooser extends FileSelectorPlatform {
  Uint8List? bytes;

  @override
  Future<XFile?> openFile({
    List<XTypeGroup>? acceptedTypeGroups,
    String? initialDirectory,
    String? confirmButtonText,
  }) async => XFile.fromData(bytes!);
}

Future<void> _pick(PatrolIntegrationTester $) async {
  await tapKey($, 'competition-theme');
  await $.tester.tap(find.text(_theme).last);
  await settle($);
}

/// Waits until a picture of this size has arrived under [finder].
Future<void> _loaded(
  PatrolIntegrationTester $,
  Finder finder,
  int width,
  int height,
) async {
  final raw = find.descendant(of: finder, matching: find.byType(RawImage));
  for (var i = 0; i < 60; i++) {
    await $.tester.pump(const Duration(milliseconds: 500));
    for (final element in raw.evaluate()) {
      final image = (element.widget as RawImage).image;
      if (image != null && image.width == width && image.height == height) {
        return;
      }
    }
  }
  fail('No picture of $width x $height arrived.');
}

/// An invented picture: a colour, a light frame (a cut picture would lose a
/// side of it) and a few words.
Future<Uint8List> _picture(
  int width,
  int height,
  Color colour,
  String words,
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
      text: words,
      style: TextStyle(color: const Color(0xFFFFFFFF), fontSize: width / 14),
    ),
    textDirection: TextDirection.ltr,
  )..layout(maxWidth: size.width);
  text.paint(canvas, Offset((size.width - text.width) / 2, size.height * 0.08));
  final image = await recorder.endRecording().toImage(width, height);
  final data = await image.toByteData(format: ui.ImageByteFormat.png);
  return data!.buffer.asUint8List();
}
