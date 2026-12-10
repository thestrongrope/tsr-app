import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../widgets/content_width_cap.dart';
import 'width_class.dart';

/// The body of a form or a reading page. While the wide layout is on it sits
/// in a centred column of at most [kMaxContentWidth], so fields and lines of
/// text do not run the width of the window (epic 271, LAYOUT-R7). Anywhere
/// else, a tablet included, it is the body unchanged.
///
/// Put it around a Scaffold's body; the app bar and any bottom bar stay full
/// width.
class ReadingWidth extends ConsumerWidget {
  final Widget child;

  const ReadingWidth({super.key, required this.child});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (!isWideLayout(context, ref)) return child;
    return ContentWidthCap(child: child);
  }
}
