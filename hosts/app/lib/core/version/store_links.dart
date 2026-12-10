import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../constants/app_constants.dart';
import '../network/api_client.dart';

/// Where the web build sends people to get the mobile apps.
///
/// The addresses are the ones `GET /app-version` publishes for the update gate
/// (`storeUrl` per platform), so the app holds no store address of its own.
/// Nothing here runs on Android or iOS. A later change adds Mac and Windows by
/// adding an entry to [_entries].

/// One download button: what it says, its icon and the address it opens.
class StoreLink {
  final String label;
  final IconData icon;
  final Uri url;

  const StoreLink({required this.label, required this.icon, required this.url});
}

/// The `/app-version` key, button text and icon of each entry, in display order.
const _entries = <({String key, String label, IconData icon})>[
  (key: 'android', label: 'Google Play', icon: Icons.android),
  (key: 'ios', label: 'App Store', icon: Icons.apple),
];

/// The links a `/app-version` body offers: one per entry whose `storeUrl` is a
/// valid `https://` address. Every other case yields no link, never an error.
List<StoreLink> storeLinksFromJson(dynamic body) {
  if (body is! Map) return const [];

  final links = <StoreLink>[];
  for (final entry in _entries) {
    final url = _httpsUrl(body[entry.key]);
    if (url == null) continue;
    links.add(StoreLink(label: entry.label, icon: entry.icon, url: url));
  }
  return links;
}

Uri? _httpsUrl(dynamic platform) {
  if (platform is! Map) return null;

  final text = platform['storeUrl'];
  if (text is! String) return null;

  final uri = Uri.tryParse(text.trim());
  if (uri == null || uri.scheme != 'https' || uri.host.isEmpty) return null;
  return uri;
}

/// Whether this is the web build. A provider so a test can say yes: `kIsWeb`
/// is false under `flutter test`.
final isWebBuildProvider = Provider<bool>((ref) => kIsWeb);

/// Fetches the raw `/app-version` body. A provider so a test can feed it.
final appVersionBodyProvider = Provider<Future<dynamic> Function()>(
  (ref) =>
      () => ApiClient().get<dynamic>(AppConstants.appVersionEndpoint),
);

/// The links to show. Empty off the web (no request is made) and for every
/// failure: the card is a courtesy and must never show an error.
final storeLinksProvider = FutureProvider<List<StoreLink>>((ref) async {
  if (!ref.watch(isWebBuildProvider)) return const [];

  try {
    return storeLinksFromJson(await ref.watch(appVersionBodyProvider)());
  } catch (e) {
    debugPrint('Store links unavailable, hiding the card: $e');
    return const [];
  }
});
