/// Updating from inside the app, through Google Play (#362).
///
/// Android only, and only for an install that came from Google Play. Every
/// other case, and every failure, answers "unavailable", and the caller then
/// shows the store-link prompt it showed before: an update must never strand a
/// member.
library;

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:in_app_update/in_app_update.dart';

import 'version_provider.dart';

/// What Google Play can do about a recommended update right now.
enum PlayUpdateState {
  /// Google Play cannot offer it. Show the store-link prompt.
  unavailable,

  /// Google Play can download it while the member keeps using the app.
  available,

  /// It is already downloaded and waits for a restart.
  downloaded,
}

/// How an update handed to Google Play ended.
enum PlayUpdateOutcome {
  /// The download finished (a background update), or Google Play took over (a
  /// full-screen update).
  done,

  /// The member said no or left.
  cancelled,

  /// It failed. Show the store-link prompt.
  unavailable,
}

/// Google Play's in-app update, behind an interface so a test can stand in.
abstract class PlayUpdater {
  /// Whether a recommended update can be downloaded, or already is.
  Future<PlayUpdateState> backgroundState();

  /// Asks the member, then downloads in the background. Completes when the
  /// download has finished, the member has said no, or it has failed.
  Future<PlayUpdateOutcome> download();

  /// Restarts the app to install a downloaded update.
  Future<void> install();

  /// Google Play's full-screen update, for a required update.
  Future<PlayUpdateOutcome> immediate();
}

/// The updater everywhere but Android: Google Play is never available.
class NoPlayUpdater implements PlayUpdater {
  const NoPlayUpdater();

  @override
  Future<PlayUpdateState> backgroundState() async =>
      PlayUpdateState.unavailable;

  @override
  Future<PlayUpdateOutcome> download() async => PlayUpdateOutcome.unavailable;

  @override
  Future<void> install() async {}

  @override
  Future<PlayUpdateOutcome> immediate() async => PlayUpdateOutcome.unavailable;
}

/// What a recommended update can do, from Google Play's answer.
PlayUpdateState backgroundStateFrom(AppUpdateInfo info) {
  if (info.installStatus == InstallStatus.downloaded) {
    return PlayUpdateState.downloaded;
  }
  if (info.updateAvailability == UpdateAvailability.updateAvailable &&
      info.flexibleUpdateAllowed) {
    return PlayUpdateState.available;
  }
  return PlayUpdateState.unavailable;
}

/// Whether Google Play can run its full-screen update. An update the member
/// left half way reports "in progress" and can be resumed.
bool immediateAllowedFrom(AppUpdateInfo info) {
  final availability = info.updateAvailability;
  final offered =
      availability == UpdateAvailability.updateAvailable ||
      availability == UpdateAvailability.developerTriggeredUpdateInProgress;
  return offered && info.immediateUpdateAllowed;
}

/// Google Play's own answer, as an outcome.
PlayUpdateOutcome outcomeFrom(AppUpdateResult result) {
  switch (result) {
    case AppUpdateResult.success:
      return PlayUpdateOutcome.done;
    case AppUpdateResult.userDeniedUpdate:
      return PlayUpdateOutcome.cancelled;
    case AppUpdateResult.inAppUpdateFailed:
      return PlayUpdateOutcome.unavailable;
  }
}

/// The real updater. An app that was not installed from Google Play makes
/// these calls throw, which is caught here and answered as "unavailable".
class GooglePlayUpdater implements PlayUpdater {
  const GooglePlayUpdater();

  @override
  Future<PlayUpdateState> backgroundState() async {
    try {
      return backgroundStateFrom(await InAppUpdate.checkForUpdate());
    } catch (e) {
      debugPrint('Google Play update check failed: $e');
      return PlayUpdateState.unavailable;
    }
  }

  @override
  Future<PlayUpdateOutcome> download() async {
    try {
      return outcomeFrom(await InAppUpdate.startFlexibleUpdate());
    } catch (e) {
      debugPrint('Google Play background update failed: $e');
      return PlayUpdateOutcome.unavailable;
    }
  }

  @override
  Future<void> install() => InAppUpdate.completeFlexibleUpdate();

  @override
  Future<PlayUpdateOutcome> immediate() async {
    try {
      final info = await InAppUpdate.checkForUpdate();
      if (!immediateAllowedFrom(info)) return PlayUpdateOutcome.unavailable;
      return outcomeFrom(await InAppUpdate.performImmediateUpdate());
    } catch (e) {
      debugPrint('Google Play full-screen update failed: $e');
      return PlayUpdateOutcome.unavailable;
    }
  }
}

final playUpdaterProvider = Provider<PlayUpdater>(
  (ref) => currentVersionPlatform() == 'android'
      ? const GooglePlayUpdater()
      : const NoPlayUpdater(),
);
