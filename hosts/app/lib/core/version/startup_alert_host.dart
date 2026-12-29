import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../features/auth/providers/auth_provider.dart';
import '../../features/parent/providers/parent_provider.dart';
import '../permissions/capabilities.dart';
import '../permissions/capabilities_updates.dart';
import '../providers/permissions_provider.dart';
import '../router/app_router.dart';
import 'play_update.dart';
import 'release_notes.dart';
import 'startup_alert.dart';
import 'update_audience.dart';
import 'update_required_screen.dart';
import 'version_gate.dart';
import 'version_provider.dart';

/// Shows the startup alerts over whatever screen the app opens on: the team's
/// announcement, and an update that has something for the signed-in member.
///
/// Wraps the app in `main.dart`'s `builder`. It never delays startup: it reads
/// the already-running [versionCheckProvider] and does nothing until that has
/// resolved, so an unresolved or failed fetch means no alert, no wait and no
/// error. A required update never reaches here — the blocking screen replaces
/// the whole app before the router exists.
class StartupAlertHost extends ConsumerStatefulWidget {
  final Widget child;

  const StartupAlertHost({super.key, required this.child});

  @override
  ConsumerState<StartupAlertHost> createState() => _StartupAlertHostState();
}

class _StartupAlertHostState extends ConsumerState<StartupAlertHost> {
  bool _announced = false;

  /// The members already considered since the app started.
  final _considered = <int>{};

  /// The dialog on screen, if any: they are shown one at a time.
  Future<void> _lastDialog = Future.value();

  @override
  Widget build(BuildContext context) {
    final check = ref.watch(versionCheckProvider).asData?.value;
    final member = ref.watch(currentUserProvider.select((u) => u?.token)) ?? 0;
    // Settled: the server's answer about this member, or a failure to get one.
    final permissionsSettled = ref.watch(
      permissionsProvider.select((s) => s.isMemberAnswer || s.error != null),
    );
    if (check == null) return widget.child;

    if (!_announced) {
      _announced = true;
      _afterFrame(() => _announce(check));
    }
    final signedIn = member > 0;
    if (signedIn &&
        permissionsSettled &&
        check.status == VersionStatus.updateRecommended &&
        _considered.add(member)) {
      _afterFrame(() => _considerUpdate(check.policy, member));
    }
    return widget.child;
  }

  /// Runs [work] after this frame. An alert is a courtesy: whatever goes wrong,
  /// the app carries on.
  void _afterFrame(Future<void> Function() work) {
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      try {
        await work();
      } catch (e) {
        debugPrint('Startup alert skipped: $e');
      }
    });
  }

  Future<void> _announce(VersionCheck check) async {
    final store = ref.read(startupAlertStoreProvider);
    final announcement = dueAnnouncement(
      status: check.status,
      announcement: check.announcement,
      dismissedId: store.dismissedAnnouncementId,
    );
    if (announcement == null) return;

    await _inTurn((context) async {
      await showDialog<void>(
        context: context,
        builder: (_) => _AnnouncementDialog(announcement: announcement),
      );
      await store.dismissAnnouncement(announcement.id);
    });
  }

  /// Offers [member] the update if something in it is for them (issue 470).
  Future<void> _considerUpdate(VersionPolicy policy, int member) async {
    final store = ref.read(startupAlertStoreProvider);
    final build = policy.recommendedBuild;
    if (build <= (store.dismissedReleaseBuild(member) ?? 0)) return;

    final offer = await _offerForMember(policy);
    if (offer == null || !_isSignedIn(member)) return;

    final alert = _ReleaseAlert(member, policy, offer);
    final play = ref.read(playUpdaterProvider);
    switch (await play.backgroundState()) {
      case PlayUpdateState.unavailable:
        await _offerFromStore(alert);
      case PlayUpdateState.downloaded:
        await _offerRestart(play);
      case PlayUpdateState.available:
        await _downloadFromPlay(play, alert);
    }
  }

  bool _isSignedIn(int member) =>
      mounted && ref.read(currentUserProvider)?.token == member;

  Future<UpdateOffer?> _offerForMember(VersionPolicy policy) async {
    final platform = ref.read(versionPlatformProvider);
    final installed = await ref.read(installedVersionProvider.future);
    final installedBuild = int.tryParse(installed.build.trim());
    if (platform == null || installedBuild == null) return null;

    final releases = await _releases();
    final newer = releasesSince(
      releases: releases,
      platform: platform,
      installedBuild: installedBuild,
      recommendedBuild: policy.recommendedBuild,
    );
    final permissions = ref.read(permissionsProvider);
    return offerFor(
      releases: releases,
      platform: platform,
      installedBuild: installedBuild,
      recommendedBuild: policy.recommendedBuild,
      audiences: Capabilities.of(
        payload: permissions.isMemberAnswer ? permissions.payload : null,
        classes: null,
      ).updateAudiences(hasChildren: await _hasChildren(newer)),
    );
  }

  /// The release list, held only while it is read.
  Future<List<Release>> _releases() async {
    final reading = ref.listenManual(releaseNotesProvider.future, (_, _) {});
    try {
      return await reading.read();
    } finally {
      reading.close();
    }
  }

  /// Whether the member is a parent, asked only when a new note is for parents.
  /// If it cannot be asked, they count as none and keep their other audiences.
  Future<bool> _hasChildren(List<Release> newer) async {
    final matters = newer
        .expand((release) => release.notes)
        .any((note) => note.audience.contains(Audience.parents.name));
    if (!matters) return false;
    try {
      final children = await ref.read(parentRepositoryProvider).getChildren();
      return children.isNotEmpty;
    } catch (e) {
      debugPrint('Children unavailable for the update offer: $e');
      return false;
    }
  }

  Future<void> _downloadFromPlay(PlayUpdater play, _ReleaseAlert alert) async {
    switch (await play.download()) {
      case PlayUpdateOutcome.done:
        await _offerRestart(play);
      case PlayUpdateOutcome.cancelled:
        // Nothing more this session. Nothing is recorded either, so the next
        // start offers the update again.
        break;
      case PlayUpdateOutcome.unavailable:
        await _offerFromStore(alert);
    }
  }

  /// The restart that finishes a downloaded update. Only the member's own
  /// choice restarts the app.
  Future<void> _offerRestart(PlayUpdater play) => _inTurn((context) async {
    final restart = await showDialog<bool>(
      context: context,
      builder: (_) => const _RestartDialog(),
    );
    if (restart == true) await play.install();
  });

  /// The app's own prompt, which opens the store listing.
  Future<void> _offerFromStore(_ReleaseAlert alert) => _inTurn((context) async {
    if (!_isSignedIn(alert.member)) return;
    final store = ref.read(startupAlertStoreProvider);
    final updated = await showDialog<bool>(
      context: context,
      builder: (_) => _ReleaseDialog(alert: alert),
    );
    // Going to the store is not a dismissal: a member who comes back
    // without updating is asked again.
    if (updated == true) return;
    await store.dismissRelease(alert.member, alert.policy.recommendedBuild);
  });

  /// Shows a dialog once the one before it has closed.
  Future<void> _inTurn(Future<void> Function(BuildContext context) show) {
    final turn = _lastDialog.then((_) async {
      final context = await _navigatorContext();
      if (context != null && context.mounted) await show(context);
    });
    _lastDialog = turn.catchError((Object _) {});
    return turn;
  }

  /// The root navigator's context, which exists only once the router has built
  /// its first frame. Waits a few frames for it rather than blocking startup.
  Future<BuildContext?> _navigatorContext() async {
    for (var attempt = 0; attempt < 30; attempt++) {
      final context = rootNavigatorKey.currentContext;
      if (context != null) return context;
      await Future<void>.delayed(const Duration(milliseconds: 100));
    }
    return null;
  }
}

/// An update to offer one member.
class _ReleaseAlert {
  const _ReleaseAlert(this.member, this.policy, this.offer);

  /// Their token, so a dismissal is remembered for them alone.
  final int member;
  final VersionPolicy policy;
  final UpdateOffer offer;
}

class _ReleaseDialog extends StatelessWidget {
  final _ReleaseAlert alert;

  const _ReleaseDialog({required this.alert});

  Future<void> _openStore(BuildContext context) async {
    final uri = Uri.tryParse(alert.policy.storeUrl);
    final messenger = ScaffoldMessenger.of(context);
    try {
      if (uri != null) {
        await launchUrl(uri, mode: LaunchMode.externalApplication);
      }
    } on PlatformException catch (e) {
      debugPrint('Store link not opened: $e');
      messenger.showSnackBar(storeNotOpened);
    }
    if (context.mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Update available'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              "What's new in ${alert.offer.version}",
              style: Theme.of(context).textTheme.titleSmall,
            ),
            if (alert.offer.notes.isNotEmpty) ...[
              const SizedBox(height: 8),
              for (final note in alert.offer.notes)
                Padding(
                  padding: const EdgeInsets.only(bottom: 4),
                  child: Text('•  $note'),
                ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(false),
          child: const Text('Later'),
        ),
        if (alert.policy.storeUrl.isNotEmpty)
          FilledButton(
            onPressed: () => _openStore(context),
            child: const Text('Update'),
          ),
      ],
    );
  }
}

class _RestartDialog extends StatelessWidget {
  const _RestartDialog();

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Update ready'),
      content: const Text(
        'The update has downloaded. Restart the app to finish installing it.',
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(false),
          child: const Text('Later'),
        ),
        FilledButton(
          onPressed: () => Navigator.of(context).pop(true),
          child: const Text('Restart'),
        ),
      ],
    );
  }
}

class _AnnouncementDialog extends StatelessWidget {
  final Announcement announcement;

  const _AnnouncementDialog({required this.announcement});

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: Text(announcement.title),
      content: announcement.body.isEmpty
          ? null
          : SingleChildScrollView(child: Text(announcement.body)),
      actions: [
        FilledButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('OK'),
        ),
      ],
    );
  }
}
