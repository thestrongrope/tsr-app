import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../layout/width_class.dart';
import 'app_scroll_behavior.dart';

/// The widest a main screen's content gets, in logical pixels. Wider windows
/// (tablets) get empty margins either side instead of a stretched layout.
const double kMaxContentWidth = 840;

/// Centres [child] and caps it at [kMaxContentWidth]. Put it around a screen's
/// body; app bars and backgrounds stay full width, and so does the scrolling: the
/// wheel works over the margins and the scrollbar is at the window's edge (#592).
///
/// A screen that lays itself out in columns on a wide window sets
/// [fillWideLayout]: the cap then applies only while the wide layout is off.
class ContentWidthCap extends ConsumerWidget {
  final Widget child;
  final bool fillWideLayout;

  const ContentWidthCap({
    super.key,
    required this.child,
    this.fillWideLayout = false,
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (fillWideLayout && isWideLayout(context, ref)) return child;
    final column = Align(
      alignment: Alignment.topCenter,
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: kMaxContentWidth),
        child: child,
      ),
    );
    // Inside a page that scrolls at full width already, such as Home's.
    final insidePage = Scrollable.maybeOf(context, axis: Axis.vertical) != null;
    return insidePage ? column : _FullWidthScroll(child: column);
  }
}

/// Scrolls the page inside [child] from anywhere in its own, wider area.
class _FullWidthScroll extends StatefulWidget {
  const _FullWidthScroll({required this.child});

  final Widget child;

  @override
  State<_FullWidthScroll> createState() => _FullWidthScrollState();
}

class _FullWidthScrollState extends State<_FullWidthScroll> {
  /// Holds the position of the page's own scrollable, for the scrollbar.
  final _page = ScrollController();

  @override
  void dispose() {
    _page.dispose();
    super.dispose();
  }

  bool _isPage(BuildContext? context) {
    final scrollable = context == null
        ? null
        : Scrollable.maybeOf(context, axis: Axis.vertical);
    return scrollable != null && isPageScrollable(scrollable.context);
  }

  /// The page may be replaced, as when its data arrives; follow the newest.
  void _follow(BuildContext context) {
    if (!_isPage(context)) return;
    final position = Scrollable.of(context, axis: Axis.vertical).position;
    if (_page.positions.contains(position)) return;
    _page.positions.toList().forEach(_page.detach);
    _page.attach(position);
  }

  /// The page's own scrollable registers first where the pointer is over it, and
  /// the resolver lets only the first one scroll.
  void _onSignal(PointerSignalEvent event) {
    if (event is! PointerScrollEvent || !_page.hasClients) return;
    final position = _page.position;
    final gone = position.context.notificationContext == null;
    if (gone || !position.physics.shouldAcceptUserOffset(position)) return;
    GestureBinding.instance.pointerSignalResolver.register(
      event,
      (_) => position.pointerScroll(event.scrollDelta.dy),
    );
  }

  @override
  Widget build(BuildContext context) {
    final body = NotificationListener<ScrollMetricsNotification>(
      onNotification: (n) {
        _follow(n.context);
        return false;
      },
      child: PageScrollbarScope(child: widget.child),
    );
    return Listener(
      behavior: HitTestBehavior.translucent,
      onPointerSignal: _onSignal,
      child: switch (Theme.of(context).platform) {
        TargetPlatform.macOS ||
        TargetPlatform.windows ||
        TargetPlatform.linux => Scrollbar(
          controller: _page,
          notificationPredicate: (n) => _isPage(n.context),
          child: body,
        ),
        _ => body,
      },
    );
  }
}
