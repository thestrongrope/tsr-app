import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/version/store_links.dart';
import '../../auth/providers/auth_provider.dart';
import '../models/connected_app.dart';
import '../repositories/connected_apps_repository.dart';

final connectedAppsRepositoryProvider = Provider<ConnectedAppsRepository>(
  (ref) => ConnectedAppsRepository(),
);

/// Every answer here is one person's: asking again when another signs in keeps
/// it from the next person on the same device. Show it only from `when` or
/// `asData`, never from `value`.
void _forThisPerson(Ref ref) =>
    ref.watch(currentUserProvider.select((user) => user?.id));

/// The name of the app behind a request.
final connectRequestProvider = FutureProvider.autoDispose
    .family<String, String>((ref, id) {
      _forThisPerson(ref);
      return ref.watch(connectedAppsRepositoryProvider).requestingApp(id);
    }, retry: (retryCount, error) => null);

/// A 404 here means the connector is off.
final connectedAppsProvider = FutureProvider.autoDispose<ConnectedApps>((ref) {
  _forThisPerson(ref);
  return ref.watch(connectedAppsRepositoryProvider).mine();
}, retry: (retryCount, error) => null);

/// Watch it only for a super admin: the server refuses the others.
final everyonesAppsProvider = FutureProvider.autoDispose<List<ConnectedApp>>((
  ref,
) {
  _forThisPerson(ref);
  return ref.watch(connectedAppsRepositoryProvider).everyone();
}, retry: (retryCount, error) => null);

/// Sends the person back to their AI app; false when it could not be opened.
typedef OpenRedirect = Future<bool> Function(Uri uri);

/// In a browser the same tab goes there; a phone hands it to its browser.
final openRedirectProvider = Provider<OpenRedirect>((ref) {
  if (ref.watch(isWebBuildProvider)) {
    return (uri) => launchUrl(uri, webOnlyWindowName: '_self');
  }
  return (uri) => launchUrl(uri, mode: LaunchMode.externalApplication);
});
