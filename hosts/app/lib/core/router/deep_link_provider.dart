import 'package:flutter/widgets.dart';
import 'package:riverpod/legacy.dart';

import '../version/store_links.dart';
import 'route_config.dart';

/// A link as the router keeps it: path and query, without scheme and host.
String pathAndQuery(Uri uri) =>
    uri.hasQuery ? '${uri.path}?${uri.query}' : uri.path;

/// The app link a phone was launched with, or null. Android names it here; the
/// web keeps its address in main.dart, and iOS sends the link after launch.
String? _launchAppLink() {
  // The binding, not PlatformDispatcher.instance, so a test can set the address.
  final binding = WidgetsFlutterBinding.ensureInitialized();
  final uri = Uri.tryParse(binding.platformDispatcher.defaultRouteName);
  if (uri == null || !AppRoutes.isAppLink(uri.path)) return null;
  return pathAndQuery(uri);
}

/// Provider to store the intended destination when an unauthenticated user
/// tries to access a protected route.
///
/// Flow:
/// 1. User opens deep link to `/profile/edit` (protected)
/// 2. Auth guard saves `/profile/edit` to this provider
/// 3. User is redirected to `/login`
/// 4. After successful login, router checks this provider
/// 5. If set, redirects to stored path and clears the provider
///
/// This enables the "redirect back to intended destination" pattern.
///
/// It starts out holding the launch link, so that link opens once and any later
/// one replaces it.
final pendingDeepLinkProvider =
    StateNotifierProvider<PendingDeepLinkNotifier, String?>((ref) {
      return PendingDeepLinkNotifier(
        ref.read(isWebBuildProvider) ? null : _launchAppLink(),
      );
    });

class PendingDeepLinkNotifier extends StateNotifier<String?> {
  PendingDeepLinkNotifier([super.launchLink]);

  /// Store a pending deep link path.
  void setPendingLink(String path) {
    debugPrint('🔗 Storing pending deep link: $path');
    state = path;
  }

  /// Get the pending deep link without consuming it.
  /// Use this in redirect logic to avoid state mutation during build.
  String? get pendingLink => state;

  /// Consume and clear the pending deep link.
  /// Returns the stored path if any, then clears it.
  /// IMPORTANT: Do not call this during widget build phase!
  /// Use after navigation completes.
  String? consumePendingLink() {
    final pending = state;
    if (pending != null) {
      debugPrint('🔗 Consuming pending deep link: $pending');
      // Delay state modification to avoid build-phase mutation error
      Future(() {
        if (mounted) state = null;
      });
    }
    return pending;
  }

  /// Clear any pending deep link without returning it.
  void clear() {
    if (state != null) {
      debugPrint('🔗 Clearing pending deep link: $state');
      // Delay state modification to avoid build-phase mutation error
      Future(() {
        if (mounted) state = null;
      });
    }
  }
}
