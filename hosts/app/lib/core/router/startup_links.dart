import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'deep_link_provider.dart';
import 'route_config.dart';

/// Wraps a screen shown before the router exists (start-up, its error, the
/// update gate). iOS hands over the link that opened the app after start-up
/// has begun, and a MaterialApp without routes crashes on it. So the link is
/// taken here, before the MaterialApp below is asked, and an app link is kept
/// for the router to restore once it knows who is here (#861).
class StartupLinks extends ConsumerStatefulWidget {
  const StartupLinks({required this.child, super.key});

  final Widget child;

  @override
  ConsumerState<StartupLinks> createState() => _StartupLinksState();
}

class _StartupLinksState extends ConsumerState<StartupLinks>
    with WidgetsBindingObserver {
  // Observers are asked in the order they were added: this one is added before
  // the child's own, and the first to answer true ends the question.
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  Future<bool> didPushRouteInformation(RouteInformation routeInformation) {
    final uri = routeInformation.uri;
    if (AppRoutes.isAppLink(uri.path)) {
      final link = uri.hasQuery ? '${uri.path}?${uri.query}' : uri.path;
      ref.read(pendingDeepLinkProvider.notifier).setPendingLink(link);
    }
    return Future.value(true);
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
