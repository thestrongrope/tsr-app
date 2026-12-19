import 'package:flutter_test/flutter_test.dart';
import 'package:in_app_update/in_app_update.dart';
import 'package:the_strong_rope/core/version/play_update.dart';

AppUpdateInfo _info({
  UpdateAvailability availability = UpdateAvailability.updateAvailable,
  bool flexible = true,
  bool immediate = true,
  InstallStatus install = InstallStatus.unknown,
}) => AppUpdateInfo(
  updateAvailability: availability,
  immediateUpdateAllowed: immediate,
  immediateAllowedPreconditions: null,
  flexibleUpdateAllowed: flexible,
  flexibleAllowedPreconditions: null,
  availableVersionCode: 30,
  installStatus: install,
  packageName: 'com.example',
  clientVersionStalenessDays: null,
  updatePriority: 0,
);

/// Reading Google Play's answer (#362). Anything short of a clear yes is
/// "unavailable", which sends the member to the store-link prompt (AIU-R6).
void main() {
  group('a recommended update', () {
    test('is available when Google Play offers a background update', () {
      expect(backgroundStateFrom(_info()), PlayUpdateState.available);
    });

    test('is downloaded when it waits for a restart', () {
      expect(
        backgroundStateFrom(_info(install: InstallStatus.downloaded)),
        PlayUpdateState.downloaded,
      );
    });

    test('is unavailable when Google Play has no newer build', () {
      expect(
        backgroundStateFrom(
          _info(availability: UpdateAvailability.updateNotAvailable),
        ),
        PlayUpdateState.unavailable,
      );
    });

    test('is unavailable when a background update is not allowed', () {
      expect(
        backgroundStateFrom(_info(flexible: false)),
        PlayUpdateState.unavailable,
      );
    });
  });

  group('a required update', () {
    test('can run when Google Play offers a full-screen update', () {
      expect(immediateAllowedFrom(_info()), isTrue);
    });

    test('can resume one the member left half way', () {
      expect(
        immediateAllowedFrom(
          _info(
            availability: UpdateAvailability.developerTriggeredUpdateInProgress,
          ),
        ),
        isTrue,
      );
    });

    test('cannot run when Google Play has no newer build', () {
      expect(
        immediateAllowedFrom(
          _info(availability: UpdateAvailability.updateNotAvailable),
        ),
        isFalse,
      );
    });

    test('cannot run when a full-screen update is not allowed', () {
      expect(immediateAllowedFrom(_info(immediate: false)), isFalse);
    });
  });

  test("Google Play's answer becomes done, cancelled or unavailable", () {
    expect(outcomeFrom(AppUpdateResult.success), PlayUpdateOutcome.done);
    expect(
      outcomeFrom(AppUpdateResult.userDeniedUpdate),
      PlayUpdateOutcome.cancelled,
    );
    expect(
      outcomeFrom(AppUpdateResult.inAppUpdateFailed),
      PlayUpdateOutcome.unavailable,
    );
  });

  test('off Android, Google Play is never available', () async {
    const updater = NoPlayUpdater();
    expect(await updater.backgroundState(), PlayUpdateState.unavailable);
    expect(await updater.download(), PlayUpdateOutcome.unavailable);
    expect(await updater.immediate(), PlayUpdateOutcome.unavailable);
  });
}
