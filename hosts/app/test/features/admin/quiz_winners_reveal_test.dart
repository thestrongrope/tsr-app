import 'dart:ui' show SemanticsAction;

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/models/quiz_admin.dart';
import 'package:the_strong_rope/features/admin/screens/quiz_winners_reveal_screen.dart';

QuizWinner _winner(
  int prize,
  int rank,
  String name, {
  int token = 1,
  String city = 'Nowhere',
  bool known = true,
  String label = 'First',
}) => QuizWinner(
  prize: prize,
  label: label,
  rank: rank,
  token: token,
  name: name,
  city: city,
  known: known,
);

Future<void> _open(
  WidgetTester tester,
  List<QuizWinner> winners, {
  Map<String, String> colors = const {},
  String? frameUrl,
}) async {
  tester.view.physicalSize = const Size(1200, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MaterialApp(
      home: QuizWinnersRevealScreen(
        quizTitle: 'Invented Quiz',
        heading: 'Daily winners, episode 1',
        winners: winners,
        colors: colors,
        frameUrl: frameUrl,
      ),
    ),
  );
}

/// Taps a prize's Reveal and lets the scramble finish. The first frame of an
/// animation has no elapsed time, so it needs a pump of its own.
Future<void> _reveal(WidgetTester tester, int prize) async {
  await tester.tap(find.byKey(Key('reveal-button-$prize')));
  await tester.pump();
  await tester.pump(const Duration(seconds: 4));
}

const _bundledFrame = 'assets/images/quiz/winners_frame.png';
const _buttonImage = 'assets/images/quiz/reveal_button.png';
const _pressedImage = 'assets/images/quiz/reveal_button_pressed.png';

Finder _imageOf(ImageProvider provider) => find.byWidgetPredicate(
  (widget) => widget is Image && widget.image == provider,
);

Finder _asset(String name) => _imageOf(AssetImage(name));

Finder _buttonImageOf(int prize, String asset) => find.descendant(
  of: find.byKey(Key('reveal-button-$prize')),
  matching: _asset(asset),
);

/// The nearest ancestor of [of] that is a Container with a colour.
Color? _cellColour(WidgetTester tester, Finder of) {
  final container = find.ancestor(of: of, matching: find.byType(Container));
  for (final element in container.evaluate()) {
    final color = (element.widget as Container).color;
    if (color != null) return color;
  }
  return null;
}

void main() {
  testWidgets('names stay covered until Reveal, then uncover', (tester) async {
    await _open(tester, [_winner(1, 1, 'Invented One', token: 4711)]);

    expect(find.text('INVENTED QUIZ'), findsOneWidget);
    expect(find.text('Daily winners, episode 1'), findsOneWidget);
    expect(find.text('First Prize Winner'), findsOneWidget);
    expect(find.text('1'), findsOneWidget, reason: 'the rank is shown');
    expect(find.text('Invented One'), findsNothing);
    expect(find.text('4711'), findsNothing);

    await tester.tap(find.byKey(const Key('reveal-button-1')));
    await tester.pump(const Duration(milliseconds: 500));
    expect(find.text('Invented One'), findsNothing, reason: 'still scrambling');

    await tester.pump(const Duration(seconds: 3));
    expect(find.text('Invented One'), findsOneWidget);
    expect(find.text('4711'), findsOneWidget);
    expect(find.text('Nowhere'), findsOneWidget);
  });

  testWidgets('a long list is uncovered at the pace of a short one', (
    tester,
  ) async {
    await _open(tester, [
      for (var rank = 1; rank <= 5; rank++)
        _winner(2, rank, 'Short $rank', label: 'Second'),
      for (var rank = 1; rank <= 15; rank++) _winner(1, rank, 'Long $rank'),
    ]);

    await tester.tap(find.byKey(const Key('reveal-button-2')));
    await tester.tap(find.byKey(const Key('reveal-button-1')));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 3100));
    expect(find.text('Short 5'), findsOneWidget);
    expect(find.text('Long 4'), findsOneWidget);
    expect(find.text('Long 7'), findsNothing, reason: 'the same pace');

    await tester.pump(const Duration(seconds: 6));
    expect(find.text('Long 15'), findsOneWidget);
  });

  testWidgets('prizes are uncovered one at a time, highest prize first', (
    tester,
  ) async {
    await _open(tester, [
      _winner(1, 1, 'Invented One', label: 'First'),
      _winner(2, 1, 'Invented Two', label: 'Second', token: 2),
    ]);

    final first = tester.getTopLeft(find.text('Second Prize Winner')).dy;
    final second = tester.getTopLeft(find.text('First Prize Winner')).dy;
    expect(first, lessThan(second), reason: 'the highest prize is on top');

    await _reveal(tester, 2);
    expect(find.text('Invented Two'), findsOneWidget);
    expect(find.text('Invented One'), findsNothing, reason: 'its own button');

    await _reveal(tester, 1);
    expect(find.text('Invented One'), findsOneWidget);
  });

  testWidgets('winners of a prize show in rank order', (tester) async {
    await _open(tester, [
      _winner(1, 2, 'Invented Two', token: 2),
      _winner(1, 1, 'Invented One', token: 1),
    ]);
    await _reveal(tester, 1);

    expect(find.text('First Prize Winners'), findsOneWidget);
    expect(
      tester.getTopLeft(find.text('Invented One')).dy,
      lessThan(tester.getTopLeft(find.text('Invented Two')).dy),
    );
  });

  testWidgets('a winner with no member record is still shown, as unknown', (
    tester,
  ) async {
    await _open(tester, [
      _winner(1, 1, '(unknown)', token: 9, city: '', known: false),
    ]);
    await _reveal(tester, 1);

    expect(find.text('Unknown member'), findsOneWidget);
    expect(find.text('9'), findsOneWidget);
    expect(find.text('(unknown)'), findsNothing);
  });

  testWidgets('the quiz colours paint the page, bad ones fall back', (
    tester,
  ) async {
    await _open(
      tester,
      [_winner(1, 1, 'Invented One')],
      colors: {'background': '#102030', 'heading': 'not a colour'},
    );

    final scaffold = tester.widget<Scaffold>(find.byType(Scaffold));
    expect(scaffold.backgroundColor, const Color(0xFF102030));
    final heading = tester.widget<Text>(find.text('Daily winners, episode 1'));
    expect(heading.style?.color, const Color(0xFF222222));
  });

  group('the look of the old page', () {
    testWidgets('the bundled frame fills the width, with no network frame', (
      tester,
    ) async {
      await _open(tester, [_winner(1, 1, 'Invented One')]);

      expect(_asset(_bundledFrame), findsOneWidget);
      expect(tester.getSize(_asset(_bundledFrame)).width, 1200);
      expect(
        find.byWidgetPredicate((w) => w is Image && w.image is NetworkImage),
        findsNothing,
      );
    });

    testWidgets('a quiz frame address is shown over the bundled frame', (
      tester,
    ) async {
      await _open(tester, [
        _winner(1, 1, 'Invented One'),
      ], frameUrl: 'https://images.invalid/frame.png');

      expect(
        _imageOf(const NetworkImage('https://images.invalid/frame.png')),
        findsOneWidget,
      );
      expect(_asset(_bundledFrame), findsOneWidget, reason: 'the fallback');
    });

    testWidgets('the content sits inside the white panel, below the banner', (
      tester,
    ) async {
      await _open(tester, [_winner(1, 1, 'Invented One')]);

      final scale = 1200 / 1920;
      final title = tester.getRect(find.byKey(const Key('reveal-title')));
      expect(title.top, greaterThanOrEqualTo(228 * scale));
      expect(title.left, greaterThanOrEqualTo(82 * scale));
      expect(title.right, lessThanOrEqualTo(1200 - 82 * scale));
    });

    testWidgets('the content scrolls when it is taller than the panel', (
      tester,
    ) async {
      tester.view.physicalSize = const Size(600, 500);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpWidget(
        MaterialApp(
          home: QuizWinnersRevealScreen(
            quizTitle: 'Invented Quiz',
            heading: 'Daily winners, episode 1',
            winners: [
              for (var i = 1; i <= 10; i++) _winner(1, i, 'Invented $i'),
            ],
            colors: const {},
          ),
        ),
      );

      await tester.drag(find.byType(Scrollable).first, const Offset(0, -400));
      await tester.pump();
      expect(tester.takeException(), isNull);
      expect(
        tester
            .state<ScrollableState>(find.byType(Scrollable).first)
            .position
            .pixels,
        greaterThan(0),
        reason: 'it moved, so it scrolls',
      );
    });

    testWidgets('the close button is there and leaves the reveal', (
      tester,
    ) async {
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => QuizWinnersRevealScreen(
                    quizTitle: null,
                    heading: 'Mega winner',
                    winners: [_winner(1, 1, 'Invented One')],
                    colors: const {},
                  ),
                ),
              ),
              child: const Text('open'),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('reveal-close')), findsOneWidget);

      await tester.tap(find.byKey(const Key('reveal-close')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('reveal-close')), findsNothing);
    });

    testWidgets('the Reveal button is the artwork, a pressed one while held', (
      tester,
    ) async {
      await _open(tester, [_winner(1, 1, 'Invented One')]);

      expect(_buttonImageOf(1, _buttonImage), findsOneWidget);
      expect(_buttonImageOf(1, _pressedImage), findsNothing);

      final gesture = await tester.startGesture(
        tester.getCenter(find.byKey(const Key('reveal-button-1'))),
      );
      await tester.pump(const Duration(milliseconds: 150));
      expect(_buttonImageOf(1, _pressedImage), findsOneWidget);
      expect(_buttonImageOf(1, _buttonImage), findsNothing);

      await gesture.up();
      await tester.pump();
      expect(find.text('Invented One'), findsNothing, reason: 'still covered');
    });

    testWidgets('after use the button is dimmed and cannot be pressed again', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      await _open(tester, [_winner(1, 1, 'Invented One')]);
      final button = find.byKey(const Key('reveal-button-1'));
      bool canTap() => tester
          .getSemantics(button)
          .getSemanticsData()
          .hasAction(SemanticsAction.tap);

      expect(tester.getSemantics(button).label, contains('Reveal'));
      expect(canTap(), isTrue);
      expect(
        tester
            .widget<Opacity>(
              find.descendant(of: button, matching: find.byType(Opacity)),
            )
            .opacity,
        1,
      );

      await _reveal(tester, 1);

      expect(canTap(), isFalse);
      expect(
        tester
            .widget<Opacity>(
              find.descendant(of: button, matching: find.byType(Opacity)),
            )
            .opacity,
        lessThan(1),
      );
      await tester.tap(button);
      await tester.pump();
      expect(find.text('Invented One'), findsOneWidget, reason: 'no restart');
      semantics.dispose();
    });

    testWidgets('the first column is Sr No, not Rank', (tester) async {
      await _open(tester, [_winner(1, 1, 'Invented One')]);

      expect(find.text('Sr No'), findsOneWidget);
      expect(find.text('Rank'), findsNothing);
    });

    testWidgets('the title is Oswald 600 over a 3px underline in the heading '
        'colour', (tester) async {
      await _open(
        tester,
        [_winner(1, 1, 'Invented One')],
        colors: {'heading': '#102030'},
      );

      final style = tester
          .widget<Text>(find.byKey(const Key('reveal-title')))
          .style!;
      expect(style.fontFamily, 'Oswald');
      expect(style.fontWeight, FontWeight.w600);
      expect(style.letterSpacing, greaterThan(0));
      expect(style.shadows, isNotEmpty);

      final underline = find
          .ancestor(
            of: find.byKey(const Key('reveal-title')),
            matching: find.byType(DecoratedBox),
          )
          .evaluate()
          .map((e) => (e.widget as DecoratedBox).decoration)
          .whereType<BoxDecoration>()
          .map((d) => d.border)
          .whereType<Border>()
          .single;
      expect(underline.bottom.width, 3);
      expect(underline.bottom.color, const Color(0xFF102030));
    });

    testWidgets('the table header is Oswald on the sub-heading colour; cells '
        'use the text colour and the bands', (tester) async {
      await _open(
        tester,
        [
          _winner(1, 1, 'Invented One'),
          _winner(1, 2, 'Invented Two', token: 2),
        ],
        colors: {
          'sub_heading': '#aa0000',
          'heading_text': '#00aa00',
          'text': '#0000aa',
          'odd': '#111111',
          'even': '#222222',
          'heading': '#555555',
        },
      );
      await _reveal(tester, 1);

      final header = tester.widget<Text>(find.text('Token'));
      expect(header.style?.fontFamily, 'Oswald');
      expect(header.style?.color, const Color(0xFF00AA00));
      expect(_cellColour(tester, find.text('Token')), const Color(0xFFAA0000));

      final cell = tester.widget<Text>(find.text('Invented One'));
      expect(cell.style?.fontFamily, isNull, reason: 'the default font');
      expect(cell.style?.color, const Color(0xFF0000AA));
      expect(cell.textAlign, TextAlign.center);
      expect(
        _cellColour(tester, find.text('Invented One')),
        const Color(0xFF222222),
      );
      expect(
        _cellColour(tester, find.text('Invented Two')),
        const Color(0xFF111111),
      );

      final prize = tester.widget<Text>(find.text('First Prize Winners'));
      expect(prize.style?.color, const Color(0xFF555555));
    });
  });

  group('parseColor', () {
    test('reads #rrggbb, rrggbb and #rgb', () {
      expect(
        QuizWinnersRevealScreen.parseColor('#ff0000'),
        const Color(0xFFFF0000),
      );
      expect(
        QuizWinnersRevealScreen.parseColor('00ff00'),
        const Color(0xFF00FF00),
      );
      expect(
        QuizWinnersRevealScreen.parseColor('#00f'),
        const Color(0xFF0000FF),
      );
    });

    test('anything else is null', () {
      expect(QuizWinnersRevealScreen.parseColor(null), isNull);
      expect(QuizWinnersRevealScreen.parseColor(''), isNull);
      expect(QuizWinnersRevealScreen.parseColor('red'), isNull);
      expect(QuizWinnersRevealScreen.parseColor('#12345'), isNull);
    });
  });
}
