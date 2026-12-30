import 'package:flutter/material.dart';

/// How every scrolling part of the app behaves: it bounces, and a page whose
/// width is capped leaves its scrollbar to [PageScrollbarScope]'s owner.
class AppScrollBehavior extends MaterialScrollBehavior {
  const AppScrollBehavior();

  @override
  ScrollPhysics getScrollPhysics(BuildContext context) =>
      const BouncingScrollPhysics();

  @override
  Widget buildScrollbar(
    BuildContext context,
    Widget child,
    ScrollableDetails details,
  ) {
    final onPage =
        axisDirectionToAxis(details.direction) == Axis.vertical &&
        isPageScrollable(context) &&
        PageScrollbarScope.isAround(context);
    return onPage ? child : super.buildScrollbar(context, child, details);
  }
}

/// Whether the vertical scrollable built by [scrollable] is the page's own, not
/// one inside it such as a text field of several lines.
bool isPageScrollable(BuildContext scrollable) =>
    Scrollable.maybeOf(scrollable, axis: Axis.vertical) == null;

/// Says that something above draws the page's scrollbar at the window's edge.
class PageScrollbarScope extends InheritedWidget {
  const PageScrollbarScope({super.key, required super.child});

  static bool isAround(BuildContext context) =>
      context.getInheritedWidgetOfExactType<PageScrollbarScope>() != null;

  @override
  bool updateShouldNotify(PageScrollbarScope oldWidget) => false;
}
