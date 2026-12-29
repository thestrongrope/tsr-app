/// Which alerts a member is owed at startup, and what they have already
/// dismissed (#519). Whether a release is worth offering at all is decided in
/// `update_audience.dart` (issue 470).
library;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:hive_ce/hive_ce.dart';

import '../constants/app_constants.dart';
import 'version_gate.dart';

/// The team's announcement, when it is due: shown once per id, signed in or
/// not.
///
/// A required update returns nothing: the blocking screen owns that case and an
/// alert must never appear under it.
Announcement? dueAnnouncement({
  required VersionStatus status,
  required Announcement? announcement,
  required String? dismissedId,
}) {
  if (status == VersionStatus.updateRequired) return null;
  return announcement?.id == dismissedId ? null : announcement;
}

/// What has been dismissed, kept on the device.
///
/// An update is remembered per member, because families share a phone and a
/// release can matter to one of them only. An announcement is public and shown
/// before sign-in, so it is remembered for the device.
class StartupAlertStore {
  static const _releaseKey = 'dismissedReleaseBuild';
  static const _announcementKey = 'dismissedAnnouncementId';

  Box get _box => Hive.box(AppConstants.settingsBoxKey);

  /// The build the member with [token] last said Later to.
  int? dismissedReleaseBuild(int token) {
    final value = _box.get('$_releaseKey:$token');
    return value is int ? value : null;
  }

  String? get dismissedAnnouncementId {
    final value = _box.get(_announcementKey);
    return value is String ? value : null;
  }

  Future<void> dismissRelease(int token, int build) =>
      _box.put('$_releaseKey:$token', build);

  Future<void> dismissAnnouncement(String id) => _box.put(_announcementKey, id);
}

final startupAlertStoreProvider = Provider<StartupAlertStore>(
  (ref) => StartupAlertStore(),
);
