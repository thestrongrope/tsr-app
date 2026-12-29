import 'dart:math';

import 'package:flutter/material.dart';

import '../models/quiz_admin.dart';

/// The winners announcement (#674): one full-screen page per reveal, in the
/// quiz's own colours, with each prize's names uncovered when the admin taps
/// its Reveal button. The web's `show_winners.php` did this; the app is where
/// it lives now.
///
/// It is built from the winners handed to it, never from a provider, so a
/// refresh behind it cannot change what the audience is looking at. Opening
/// the reveal again reads the newest winners.
class QuizWinnersRevealScreen extends StatelessWidget {
  const QuizWinnersRevealScreen({
    super.key,
    required this.quizTitle,
    required this.heading,
    required this.winners,
    required this.colors,
    this.frameUrl,
  });

  /// The quiz's title from its settings, if the sheet has one.
  final String? quizTitle;

  /// What is being revealed: "Daily winners, episode 3", "Mega winner".
  final String heading;
  final List<QuizWinner> winners;

  /// The sheet's colours by name, as written; unreadable ones fall back.
  final Map<String, String> colors;

  /// This quiz's own frame picture (an https address); the bundled frame is
  /// shown when it is null, still loading or cannot be loaded.
  final String? frameUrl;

  /// `#rgb`, `#rrggbb` or the same without the `#`; anything else is null.
  static Color? parseColor(String? text) {
    if (text == null) return null;
    var hex = text.trim();
    if (hex.startsWith('#')) hex = hex.substring(1);
    if (hex.length == 3) hex = hex.split('').map((c) => '$c$c').join();
    if (hex.length != 6) return null;
    final value = int.tryParse(hex, radix: 16);
    return value == null ? null : Color(0xFF000000 | value);
  }

  Color _color(String name, Color fallback) =>
      parseColor(colors[name]) ?? fallback;

  /// Winners by prize, the highest prize first, as the web showed them.
  Map<int, List<QuizWinner>> _byPrize() {
    final byPrize = <int, List<QuizWinner>>{};
    for (final winner in winners) {
      byPrize.putIfAbsent(winner.prize, () => []).add(winner);
    }
    final prizes = byPrize.keys.toList()..sort((a, b) => b.compareTo(a));
    return {
      for (final prize in prizes)
        prize: byPrize[prize]!..sort((a, b) => a.rank.compareTo(b.rank)),
    };
  }

  @override
  Widget build(BuildContext context) {
    final size = MediaQuery.sizeOf(context);
    final background = _color('background', const Color(0xFFFFFFFF));
    final headingColor = _color('heading', const Color(0xFF222222));
    final style = _RevealStyle(
      // The old page sized its text in vw and vh; these keep a phone readable.
      dataSize: (size.width * 0.015).clamp(14.0, 40.0),
      prizeSize: (size.height * 0.04).clamp(18.0, 48.0),
      titleSize: (size.height * 0.07).clamp(24.0, 84.0),
      buttonWidth: (size.width * 0.14).clamp(120.0, 300.0),
      heading: headingColor,
      subHeading: _color('sub_heading', const Color(0xFFDDDDDD)),
      headingText: _color('heading_text', const Color(0xFF222222)),
      odd: _color('odd', const Color(0xFFF2F2F2)),
      even: _color('even', const Color(0xFFFFFFFF)),
      text: _color('text', const Color(0xFF222222)),
    );
    final prizes = _byPrize();

    // The frame is drawn as wide as the screen, as the old page did; the
    // white panel inside it starts below the banner.
    final unit = size.width / _frameWidth;
    final frameHeight = size.width * _frameHeight / _frameWidth;
    final panelLeft = _panelMargin * unit;
    final panelTop = _panelTop * unit;

    return Scaffold(
      backgroundColor: background,
      body: Stack(
        children: [
          Positioned(
            top: 0,
            left: 0,
            right: 0,
            child: _Frame(width: size.width, url: frameUrl),
          ),
          if (size.height > frameHeight)
            Positioned(
              top: frameHeight - 1,
              left: panelLeft,
              right: panelLeft,
              bottom: 0,
              child: const ColoredBox(color: Colors.white),
            ),
          Positioned(
            top: panelTop,
            left: panelLeft,
            right: panelLeft,
            bottom: 0,
            child: Center(
              child: ConstrainedBox(
                constraints: BoxConstraints(maxWidth: 1400 * unit),
                child: ListView(
                  padding: EdgeInsets.fromLTRB(
                    12,
                    24 * unit,
                    12,
                    max(80, 200 * unit),
                  ),
                  children: [
                    if (quizTitle != null) _title(quizTitle!, style),
                    Text(
                      heading,
                      key: const Key('reveal-heading'),
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        color: headingColor,
                        fontSize: style.dataSize,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                    for (final entry in prizes.entries)
                      _PrizeSection(
                        key: ValueKey('reveal-prize-${entry.key}'),
                        prize: entry.key,
                        winners: entry.value,
                        style: style,
                      ),
                  ],
                ),
              ),
            ),
          ),
          SafeArea(
            child: Align(
              alignment: Alignment.topLeft,
              child: Padding(
                padding: const EdgeInsets.all(8),
                child: IconButton(
                  key: const Key('reveal-close'),
                  tooltip: 'Close',
                  style: IconButton.styleFrom(
                    backgroundColor: Colors.black54,
                    foregroundColor: Colors.white,
                  ),
                  icon: const Icon(Icons.close),
                  onPressed: () => Navigator.of(context).maybePop(),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }

  /// The old page's title: Oswald, uppercase, a soft shadow, a 3px line under it.
  Widget _title(String text, _RevealStyle style) => Container(
    margin: const EdgeInsets.only(bottom: 16),
    padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 12),
    decoration: BoxDecoration(
      border: Border(bottom: BorderSide(color: style.heading, width: 3)),
    ),
    child: Text(
      text.toUpperCase(),
      key: const Key('reveal-title'),
      textAlign: TextAlign.center,
      style: TextStyle(
        fontFamily: 'Oswald',
        fontSize: style.titleSize,
        fontWeight: FontWeight.w600,
        color: style.heading,
        letterSpacing: 4,
        shadows: const [
          Shadow(offset: Offset(2, 2), blurRadius: 4, color: Color(0x33000000)),
        ],
      ),
    ),
  );
}

/// The frame picture is laid out at its own size, 1920 by 1080; the panel's
/// left and right margin and its top edge, in the same units, were measured
/// on the picture.
const double _frameWidth = 1920;
const double _frameHeight = 1080;
const double _panelMargin = 90;
const double _panelTop = 240;

/// The frame: the bundled picture always, with the quiz's own over it once it
/// has loaded. While it loads, or if it fails, the bundled one stays.
class _Frame extends StatelessWidget {
  const _Frame({required this.width, required this.url});

  static const bundled = 'assets/images/quiz/winners_frame.png';

  final double width;
  final String? url;

  @override
  Widget build(BuildContext context) {
    final address = url;
    return Stack(
      children: [
        Image.asset(bundled, width: width, fit: BoxFit.fitWidth),
        if (address != null)
          Image.network(
            address,
            width: width,
            fit: BoxFit.fitWidth,
            frameBuilder: (context, child, frame, loadedSync) =>
                frame == null && !loadedSync ? const SizedBox.shrink() : child,
            errorBuilder: (context, error, stack) => const SizedBox.shrink(),
          ),
      ],
    );
  }
}

class _RevealStyle {
  const _RevealStyle({
    required this.dataSize,
    required this.prizeSize,
    required this.titleSize,
    required this.buttonWidth,
    required this.heading,
    required this.subHeading,
    required this.headingText,
    required this.odd,
    required this.even,
    required this.text,
  });

  final double dataSize;
  final double prizeSize;
  final double titleSize;
  final double buttonWidth;
  final Color heading;
  final Color subHeading;
  final Color headingText;
  final Color odd;
  final Color even;
  final Color text;
}

/// The "Generate now" artwork as a button: the pressed picture while held,
/// dimmed and dead once used.
class _RevealButton extends StatefulWidget {
  const _RevealButton({
    super.key,
    required this.width,
    required this.used,
    required this.onPressed,
  });

  static const normal = 'assets/images/quiz/reveal_button.png';
  static const pressed = 'assets/images/quiz/reveal_button_pressed.png';

  /// The artwork's own size, so the button has its height before it loads.
  static const imageWidth = 328;
  static const imageHeight = 69;

  final double width;
  final bool used;
  final VoidCallback onPressed;

  @override
  State<_RevealButton> createState() => _RevealButtonState();
}

class _RevealButtonState extends State<_RevealButton> {
  bool _down = false;

  void _setDown(bool down) {
    if (_down != down) setState(() => _down = down);
  }

  @override
  Widget build(BuildContext context) {
    final used = widget.used;
    return Semantics(
      button: true,
      enabled: !used,
      label: 'Reveal',
      excludeSemantics: true,
      onTap: used ? null : widget.onPressed,
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTapDown: used ? null : (_) => _setDown(true),
        onTapUp: used ? null : (_) => _setDown(false),
        onTapCancel: used ? null : () => _setDown(false),
        onTap: used ? null : widget.onPressed,
        child: Opacity(
          opacity: used ? 0.4 : 1,
          child: Image.asset(
            _down && !used ? _RevealButton.pressed : _RevealButton.normal,
            width: widget.width,
            height:
                widget.width *
                _RevealButton.imageHeight /
                _RevealButton.imageWidth,
            gaplessPlayback: true,
          ),
        ),
      ),
    );
  }
}

/// One prize: its heading, a Reveal button, and the winners' rows, blank until
/// revealed and then scrambled into place, at the same pace however many there
/// are.
class _PrizeSection extends StatefulWidget {
  const _PrizeSection({
    super.key,
    required this.prize,
    required this.winners,
    required this.style,
  });

  final int prize;
  final List<QuizWinner> winners;
  final _RevealStyle style;

  @override
  State<_PrizeSection> createState() => _PrizeSectionState();
}

class _PrizeSectionState extends State<_PrizeSection>
    with SingleTickerProviderStateMixin {
  static const _scrambleChars = 'zpxVpasdfh86136░█▒▓>';
  static const _perWinner = Duration(milliseconds: 600);

  /// A prize with a few winners is not over at once.
  static const _shortest = Duration(seconds: 3);

  late final AnimationController _controller = AnimationController(
    vsync: this,
    duration: _duration(widget.winners.length),
  );
  final _random = Random();
  bool _started = false;

  static Duration _duration(int winners) {
    final paced = _perWinner * winners;
    return paced > _shortest ? paced : _shortest;
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  void _reveal() {
    setState(() => _started = true);
    if (MediaQuery.disableAnimationsOf(context)) {
      _controller.value = 1;
    } else {
      _controller.forward(from: 0);
    }
  }

  String _name(QuizWinner winner) =>
      winner.known ? winner.name : 'Unknown member';

  /// The text of every uncovered cell, in reading order; the scramble moves
  /// through them one character at a time.
  List<String> _cells() => [
    for (final winner in widget.winners) ...[
      '${winner.token}',
      _name(winner),
      winner.city,
    ],
  ];

  List<String> _shown(double progress) {
    final cells = _cells();
    final total = cells.fold<int>(0, (sum, cell) => sum + cell.length);
    var left = (progress * total).floor();
    final shown = <String>[];
    for (final cell in cells) {
      if (progress >= 1 || left >= cell.length) {
        shown.add(cell);
      } else if (left > 0) {
        shown.add(
          cell.substring(0, left) +
              _scrambleChars[_random.nextInt(_scrambleChars.length)],
        );
      } else {
        shown.add('');
      }
      left = max(0, left - cell.length);
    }
    return shown;
  }

  /// A table cell on its own band; the 4px gap round it is the old page's
  /// table spacing.
  Widget _cell(
    String text,
    _RevealStyle style, {
    required Color band,
    required Color color,
    bool header = false,
    bool italic = false,
  }) => Container(
    color: band,
    margin: const EdgeInsets.all(2),
    padding: const EdgeInsets.all(5),
    child: Text(
      text.isEmpty ? ' ' : text,
      textAlign: TextAlign.center,
      style: TextStyle(
        color: color,
        fontSize: style.dataSize,
        fontFamily: header ? 'Oswald' : null,
        fontWeight: header ? FontWeight.w500 : null,
        fontStyle: italic ? FontStyle.italic : FontStyle.normal,
      ),
    ),
  );

  @override
  Widget build(BuildContext context) {
    final style = widget.style;
    final label = widget.winners.first.label.isEmpty
        ? 'Prize'
        : widget.winners.first.label;
    final plural = widget.winners.length > 1 ? 's' : '';

    return Padding(
      padding: EdgeInsets.only(top: style.prizeSize * 1.5),
      child: AnimatedBuilder(
        animation: _controller,
        builder: (context, _) {
          final shown = _started ? _shown(_controller.value) : null;
          return Column(
            children: [
              Wrap(
                alignment: WrapAlignment.center,
                crossAxisAlignment: WrapCrossAlignment.center,
                spacing: 24,
                children: [
                  Text(
                    '$label Prize Winner$plural',
                    style: TextStyle(
                      color: style.heading,
                      fontSize: style.prizeSize,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                  _RevealButton(
                    key: Key('reveal-button-${widget.prize}'),
                    width: style.buttonWidth,
                    used: _started,
                    onPressed: _reveal,
                  ),
                ],
              ),
              const SizedBox(height: 12),
              Table(
                columnWidths: const {
                  0: FlexColumnWidth(1),
                  1: FlexColumnWidth(2),
                  2: FlexColumnWidth(4),
                  3: FlexColumnWidth(3),
                },
                children: [
                  TableRow(
                    children: [
                      for (final title in ['Sr No', 'Token', 'Name', 'City'])
                        _cell(
                          title,
                          style,
                          band: style.subHeading,
                          color: style.headingText,
                          header: true,
                        ),
                    ],
                  ),
                  for (var i = 0; i < widget.winners.length; i++)
                    TableRow(
                      key: ValueKey('reveal-row-${widget.prize}-$i'),
                      children: _row(i, shown, style),
                    ),
                ],
              ),
            ],
          );
        },
      ),
    );
  }

  List<Widget> _row(int i, List<String>? shown, _RevealStyle style) {
    final band = i.isEven ? style.even : style.odd;
    Widget cell(String text, {bool italic = false}) =>
        _cell(text, style, band: band, color: style.text, italic: italic);
    final cells = [
      cell('${widget.winners[i].rank}'),
      cell(shown?[i * 3] ?? ''),
      cell(shown?[i * 3 + 1] ?? '', italic: !widget.winners[i].known),
      cell(shown?[i * 3 + 2] ?? ''),
    ];
    // A TableRow's key is not a widget's, so each cell carries one a test can find.
    return [
      for (var column = 0; column < cells.length; column++)
        KeyedSubtree(
          key: ValueKey('reveal-cell-${widget.prize}-$i-$column'),
          child: cells[column],
        ),
    ];
  }
}
