import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../layout/width_class.dart';

/// The widest a main screen's content gets, in logical pixels. Wider windows
/// (tablets) get empty margins either side instead of a stretched layout.
const double kMaxContentWidth = 840;

/// Centres [child] and caps it at [kMaxContentWidth]. Put it around a screen's
/// body; app bars and backgrounds stay full width.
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
    return Align(
      alignment: Alignment.topCenter,
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: kMaxContentWidth),
        child: child,
      ),
    );
  }
}
