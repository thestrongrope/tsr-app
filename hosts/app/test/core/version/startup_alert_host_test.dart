import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/version/play_update.dart';
import 'package:the_strong_rope/core/version/startup_alert.dart';
import 'package:the_strong_rope/core/version/startup_alert_host.dart';
import 'package:the_strong_rope/core/version/version_gate.dart';
import 'package:the_strong_rope/core/version/version_provider.dart';

import '../../support/broken_links.dart';

/// Dismissals held in memory, so the test needs no Hive box.
class _MemoryStore extends StartupAlertStore {
  int? release;
  String? announcement;

  @override
  int? get dismissedReleaseBuild => release;

  @override
  String? get dismissedAnnouncementId => announcement;

  @override
  Future<void> dismissRelease(int build) async => release = build;

  @override
  Future<void> dismissAnnouncement(String id) async => announcement = id;
}

/// Google Play, answering as the test says.
class _FakePlay implements PlayUpdater {
  _FakePlay({required this.state, this.outcome = PlayUpdateOutcome.done});

  final PlayUpdateState state;
  final PlayUpdateOutcome outcome;
  int downloads = 0;
  int installs = 0;

  @override
  Future<PlayUpdateState> backgroundState() async => state;

  @override
  Future<PlayUpdateOutcome> download() async {
    downloads++;
    return outcome;
  }

  @override
  Future<void> install() async => installs++;

  @override
  Future<PlayUpdateOutcome> immediate() async => PlayUpdateOutcome.unavailable;
}

const _policy = VersionPolicy(
  minimumBuild: 1,
  recommendedBuild: 16,
  storeUrl: 'https://example.invalid/app',
  latest: ReleaseNotes(version: '1.0.7', notes: ['Hour and minute buttons']),
);

const _news = Announcement(id: 'a1', title: 'New initiative', body: 'Join us.');

Widget _app({
  required _MemoryStore store,
  required Future<VersionCheck> Function() check,
  PlayUpdater play = const NoPlayUpdater(),
}) {
  return ProviderScope(
    overrides: [
      playUpdaterProvider.overrideWithValue(play),
      startupAlertStoreProvider.overrideWithValue(store),
      versionCheckProvider.overrideWith((ref) => check()),
    ],
    child: MaterialApp(
      navigatorKey: rootNavigatorKey,
      builder: (context, child) => StartupAlertHost(child: child!),
      home: const Scaffold(body: Text('home')),
    ),
  );
}

VersionCheck _check({
  VersionStatus status = VersionStatus.updateRecommended,
  Announcement? announcement,
}) => (status: status, policy: _policy, announcement: announcement);

/// The startup alert as a member meets it: shown once, not again once
/// dismissed, never when nothing could be read, never under the blocking
/// screen (#519).
void main() {
  testWidgets(
    'a newer release is offered with its notes, and Later dismisses it',
    (tester) async {
      final store = _MemoryStore();
      await tester.pumpWidget(_app(store: store, check: () async => _check()));
      await tester.pumpAndSettle();

      expect(find.text('Update available'), findsOneWidget);
      expect(find.text("What's new in 1.0.7"), findsOneWidget);
      expect(find.text('•  Hour and minute buttons'), findsOneWidget);
      expect(find.text('Update'), findsOneWidget);

      await tester.tap(find.text('Later'));
      await tester.pumpAndSettle();

      expect(find.text('Update available'), findsNothing);
      expect(store.release, 16);
    },
  );

  testWidgets('a store that cannot be opened closes the prompt and says so', (
    tester,
  ) async {
    breakLinks(tester);
    final store = _MemoryStore();
    await tester.pumpWidget(_app(store: store, check: () async => _check()));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();

    expect(find.text('Update available'), findsNothing);
    expect(find.textContaining("Couldn't open the store"), findsOneWidget);
    // Not a dismissal: the next start asks again.
    expect(store.release, isNull);
  });

  testWidgets('a dismissed release is not shown again on the next launch', (
    tester,
  ) async {
    final store = _MemoryStore()..release = 16;
    await tester.pumpWidget(_app(store: store, check: () async => _check()));
    await tester.pumpAndSettle();

    expect(find.text('Update available'), findsNothing);
  });

  testWidgets('the release comes first, then the announcement, one at a time', (
    tester,
  ) async {
    final store = _MemoryStore();
    await tester.pumpWidget(
      _app(
        store: store,
        check: () async => _check(announcement: _news),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Update available'), findsOneWidget);
    expect(find.text('New initiative'), findsNothing, reason: 'one at a time');

    await tester.tap(find.text('Later'));
    await tester.pumpAndSettle();

    expect(find.text('New initiative'), findsOneWidget);
    expect(find.text('Join us.'), findsOneWidget);

    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    expect(find.text('New initiative'), findsNothing);
    expect(store.announcement, 'a1');
  });

  testWidgets('an announcement alone is shown once and not again', (
    tester,
  ) async {
    final store = _MemoryStore();
    await tester.pumpWidget(
      _app(
        store: store,
        check: () async =>
            _check(status: VersionStatus.ok, announcement: _news),
      ),
    );
    await tester.pumpAndSettle();
    expect(find.text('New initiative'), findsOneWidget);
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    await tester.pumpWidget(
      _app(
        store: store,
        check: () async =>
            _check(status: VersionStatus.ok, announcement: _news),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('New initiative'), findsNothing);
  });

  testWidgets('a failed fetch shows nothing and does not throw', (
    tester,
  ) async {
    await tester.pumpWidget(
      _app(
        store: _MemoryStore(),
        check: () async => throw Exception('offline'),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('home'), findsOneWidget);
    expect(find.byType(AlertDialog), findsNothing);
  });

  testWidgets('a required update shows no alert', (tester) async {
    await tester.pumpWidget(
      _app(
        store: _MemoryStore(),
        check: () async =>
            _check(status: VersionStatus.updateRequired, announcement: _news),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byType(AlertDialog), findsNothing);
  });

  testWidgets(
    'a release with no notes still offers the update, without a list',
    (tester) async {
      const bare = VersionPolicy(
        minimumBuild: 1,
        recommendedBuild: 16,
        storeUrl: 'https://example.invalid/app',
        latest: ReleaseNotes(version: '1.0.7', notes: []),
      );
      await tester.pumpWidget(
        _app(
          store: _MemoryStore(),
          check: () async => (
            status: VersionStatus.updateRecommended,
            policy: bare,
            announcement: null,
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Update'), findsOneWidget);
      expect(find.textContaining('•'), findsNothing);
    },
  );

  group('on Android from Google Play (#362)', () {
    testWidgets('AIU-R3, R4: the update downloads without the store prompt, '
        'then a restart is offered', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.available);
      await tester.pumpWidget(
        _app(store: _MemoryStore(), check: () async => _check(), play: play),
      );
      await tester.pumpAndSettle();

      expect(play.downloads, 1);
      expect(find.text('Update available'), findsNothing);
      expect(find.text('Update ready'), findsOneWidget);

      await tester.tap(find.text('Restart'));
      await tester.pumpAndSettle();

      expect(play.installs, 1);
    });

    testWidgets('AIU-R5: Later on the restart offer does not restart, and '
        'nothing is recorded as dismissed', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.available);
      final store = _MemoryStore();
      await tester.pumpWidget(
        _app(store: store, check: () async => _check(), play: play),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text('Later'));
      await tester.pumpAndSettle();

      expect(find.text('Update ready'), findsNothing);
      expect(play.installs, 0);
      expect(store.release, isNull, reason: 'offered again on the next start');
    });

    testWidgets('a downloaded update waiting from an earlier start offers the '
        'restart without downloading again', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.downloaded);
      await tester.pumpWidget(
        _app(store: _MemoryStore(), check: () async => _check(), play: play),
      );
      await tester.pumpAndSettle();

      expect(play.downloads, 0);
      expect(find.text('Update ready'), findsOneWidget);
    });

    testWidgets('AIU-R8: a member who says no to Google Play sees no other '
        'update prompt', (tester) async {
      final play = _FakePlay(
        state: PlayUpdateState.available,
        outcome: PlayUpdateOutcome.cancelled,
      );
      await tester.pumpWidget(
        _app(store: _MemoryStore(), check: () async => _check(), play: play),
      );
      await tester.pumpAndSettle();

      expect(find.byType(AlertDialog), findsNothing);
    });

    testWidgets('AIU-R6: when Google Play cannot offer the update, the '
        'store-link prompt is shown', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.unavailable);
      await tester.pumpWidget(
        _app(store: _MemoryStore(), check: () async => _check(), play: play),
      );
      await tester.pumpAndSettle();

      expect(play.downloads, 0);
      expect(find.text('Update available'), findsOneWidget);
    });

    testWidgets('AIU-R6: when the download fails, the store-link prompt is '
        'shown', (tester) async {
      final play = _FakePlay(
        state: PlayUpdateState.available,
        outcome: PlayUpdateOutcome.unavailable,
      );
      await tester.pumpWidget(
        _app(store: _MemoryStore(), check: () async => _check(), play: play),
      );
      await tester.pumpAndSettle();

      expect(find.text('Update available'), findsOneWidget);
    });

    testWidgets('the announcement does not wait for the download', (
      tester,
    ) async {
      final play = _FakePlay(
        state: PlayUpdateState.available,
        outcome: PlayUpdateOutcome.cancelled,
      );
      await tester.pumpWidget(
        _app(
          store: _MemoryStore(),
          check: () async => _check(announcement: _news),
          play: play,
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('New initiative'), findsOneWidget);
    });
  });
}
