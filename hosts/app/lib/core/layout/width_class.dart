import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// How wide the window is, in the four classes every screen lays out by
/// (epic 271). This is the one place the widths are written.
enum WidthClass {
  /// A phone.
  compact,

  /// A tablet, or a narrow browser window.
  medium,

  /// A laptop (13 to 15 inches) or a browser window of that size.
  wide,

  /// A large monitor (24 inches and above).
  extraWide;

  static const double mediumFrom = 600;
  static const double wideFrom = 1200;
  static const double extraWideFrom = 1800;

  static WidthClass of(double width) {
    if (width >= extraWideFrom) return WidthClass.extraWide;
    if (width >= wideFrom) return WidthClass.wide;
    if (width >= mediumFrom) return WidthClass.medium;
    return WidthClass.compact;
  }

  /// The class of the window [context] is in.
  static WidthClass ofContext(BuildContext context) =>
      of(MediaQuery.sizeOf(context).width);

  /// Wide enough for the side navigation and multi-column pages.
  bool get isWide => index >= WidthClass.wide.index;
}

/// Whether this build may use the wide layout at all: the web and the desktop
/// apps. Phones and tablets keep their layout at any width. A provider so a
/// test can say yes.
final wideLayoutPlatformProvider = Provider<bool>((ref) {
  if (kIsWeb) return true;
  return switch (defaultTargetPlatform) {
    TargetPlatform.macOS ||
    TargetPlatform.windows ||
    TargetPlatform.linux => true,
    _ => false,
  };
});

/// Whether the wide layout is on here: a wide window, on the web or a desktop
/// app. The one test the frame and every adapted screen share.
bool isWideLayout(BuildContext context, WidgetRef ref) =>
    ref.watch(wideLayoutPlatformProvider) &&
    WidthClass.ofContext(context).isWide;
