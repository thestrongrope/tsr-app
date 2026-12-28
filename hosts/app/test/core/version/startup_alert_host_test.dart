import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/version/play_update.dart';
import 'package:the_strong_rope/core/version/release_notes.dart';
import 'package:the_strong_rope/core/version/startup_alert.dart';
import 'package:the_strong_rope/core/version/startup_alert_host.dart';
import 'package:the_strong_rope/core/version/version_gate.dart';
import 'package:the_strong_rope/core/version/version_provider.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/parent/providers/parent_provider.dart';
import 'package:the_strong_rope/features/parent/repositories/parent_repository.dart';

import '../../support/broken_links.dart';

/// Dismissals held in memory, so the test needs no Hive box.
class _MemoryStore extends StartupAlertStore {
  final releases = <int, int>{};
  String? announcement;

  @override
  int? dismissedReleaseBuild(int token) => releases[token];

  @override
  String? get dismissedAnnouncementId => announcement;

  @override
  Future<void> dismissRelease(int token, int build) async =>
      releases[token] = build;

  @override
  Future<void> dismissAnnouncement(String id) async => announcement = id;
}

/// Who is signed in, changed by the test.
class _SignedIn extends Notifier<User?> {
  _SignedIn(this._first);

  final User? _first;

  @override
  User? build() => _first;

  void change(User? user) => state = user;
}

/// The server's permission answer, set by the test.
class _FakePermissions extends PermissionsNotifier {
  _FakePermissions(PermissionsState first) {
    state = first;
  }

  void answer(PermissionsState next) => state = next;
}

class _FakeParents extends ParentRepository {
  _FakeParents(this._children);

  final List<dynamic> Function() _children;
  int reads = 0;

  @override
  Future<List<dynamic>> fetchChildrenJson() async {
    reads++;
    return _children();
  }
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
);

const _news = Announcement(id: 'a1', title: 'New initiative', body: 'Join us.');

const _member = 900001;
const _otherMember = 900002;

User _user(int token) => User(
  id: token,
  token: token,
  email: 'm.$token@example.invalid',
  name: 'Member',
  roleId: 0,
);

PermissionsState _may([PermissionScopes scopes = const PermissionScopes()]) =>
    PermissionsState(
      payload: PermissionsPayload(
        version: 5,
        permissions: const [],
        scopes: scopes,
        issuedAt: 'x',
      ),
    );

final _teacher = _may(const PermissionScopes(taught: [1]));

/// The release the member has, and the one offered with [notes].
List<Release> _list(List<ReleaseNote> notes) => [
  Release(
    version: '1.0.7',
    date: '2030-01-08',
    notes: notes,
    builds: const {'ios': 16},
  ),
  const Release(
    version: '1.0.6',
    date: '2030-01-01',
    notes: [],
    builds: {'ios': 15},
  ),
];

const _forAll = ReleaseNote('Hour and minute buttons');
const _forTeachers = ReleaseNote('Class form', audience: ['teachers']);
const _forAdmins = ReleaseNote('Weekly check', audience: ['admins']);
const _forParents = ReleaseNote('Child sessions', audience: ['parents']);

/// The app under test, and the switches a test turns while it runs.
class _App {
  _App({
    _MemoryStore? store,
    Future<VersionCheck> Function()? check,
    this.play = const NoPlayUpdater(),
    List<ReleaseNote> notes = const [_forAll],
    Future<List<Release>> Function()? releases,
    int? member = _member,
    PermissionsState? permissions,
    List<dynamic> Function()? children,
  }) : store = store ?? _MemoryStore(),
       check = check ?? (() async => _check()),
       releases = releases ?? (() async => _list(notes)),
       permissions = _FakePermissions(permissions ?? _may()),
       parents = _FakeParents(children ?? () => const []),
       signedIn = NotifierProvider(
         () => _SignedIn(member == null ? null : _user(member)),
       );

  final _MemoryStore store;
  final Future<VersionCheck> Function() check;
  final PlayUpdater play;
  final Future<List<Release>> Function() releases;
  final _FakePermissions permissions;
  final _FakeParents parents;
  final NotifierProvider<_SignedIn, User?> signedIn;

  Future<void> start(WidgetTester tester) async {
    await tester.pumpWidget(
      ProviderScope(
        key: UniqueKey(),
        overrides: [
          playUpdaterProvider.overrideWithValue(play),
          startupAlertStoreProvider.overrideWithValue(store),
          versionCheckProvider.overrideWith((ref) => check()),
          versionPlatformProvider.overrideWithValue('ios'),
          installedVersionProvider.overrideWith(
            (ref) async => (version: '1.0.6', build: '15'),
          ),
          releaseNotesProvider.overrideWith((ref) => releases()),
          currentUserProvider.overrideWith((ref) => ref.watch(signedIn)),
          permissionsProvider.overrideWith((ref) => permissions),
          parentRepositoryProvider.overrideWithValue(parents),
        ],
        child: MaterialApp(
          navigatorKey: rootNavigatorKey,
          builder: (context, child) => StartupAlertHost(child: child!),
          home: const Scaffold(body: Text('home')),
        ),
      ),
    );
    await tester.pumpAndSettle();
  }

  Future<void> signIn(WidgetTester tester, int? token) async {
    final container = ProviderScope.containerOf(
      tester.element(find.byType(MaterialApp)),
    );
    container
        .read(signedIn.notifier)
        .change(token == null ? null : _user(token));
    await tester.pumpAndSettle();
  }
}

VersionCheck _check({
  VersionStatus status = VersionStatus.updateRecommended,
  Announcement? announcement,
}) => (status: status, policy: _policy, announcement: announcement);

final _offered = find.text('Update available');

/// The startup alerts as a member meets them: an update only when something in
/// it is for them (issue 470), each shown once, never when nothing could be
/// read, never under the blocking screen (#519).
void main() {
  testWidgets(
    'a newer release is offered with its notes, and Later dismisses it',
    (tester) async {
      final app = _App();
      await app.start(tester);

      expect(_offered, findsOneWidget);
      expect(find.text("What's new in 1.0.7"), findsOneWidget);
      expect(find.text('•  Hour and minute buttons'), findsOneWidget);
      expect(find.text('Update'), findsOneWidget);

      await tester.tap(find.text('Later'));
      await tester.pumpAndSettle();

      expect(_offered, findsNothing);
      expect(app.store.releases, {_member: 16});
    },
  );

  testWidgets('a store that cannot be opened closes the prompt and says so', (
    tester,
  ) async {
    breakLinks(tester);
    final app = _App();
    await app.start(tester);
    await tester.tap(find.text('Update'));
    await tester.pumpAndSettle();

    expect(_offered, findsNothing);
    expect(find.textContaining("Couldn't open the store"), findsOneWidget);
    // Not a dismissal: the next start asks again.
    expect(app.store.releases, isEmpty);
  });

  group('who is asked (issue 470)', () {
    testWidgets('R19: a student is not asked about a release for teachers', (
      tester,
    ) async {
      final app = _App(
        notes: const [_forTeachers],
        permissions: _may(const PermissionScopes(enrolled: [1])),
      );
      await app.start(tester);

      expect(find.text('home'), findsOneWidget);
      expect(_offered, findsNothing);
      expect(app.store.releases, isEmpty, reason: 'nobody pressed Later');
    });

    testWidgets('R21: a teacher sees their notes and not the admins\'', (
      tester,
    ) async {
      await _App(
        notes: const [_forAll, _forTeachers, _forAdmins],
        permissions: _teacher,
      ).start(tester);

      expect(find.text('•  Hour and minute buttons'), findsOneWidget);
      expect(find.text('•  Class form'), findsOneWidget);
      expect(find.text('•  Weekly check'), findsNothing);
    });

    testWidgets('R22: nobody signed in is not asked; an announcement shows', (
      tester,
    ) async {
      final app = _App(
        member: null,
        check: () async => _check(announcement: _news),
        permissions: const PermissionsState(
          payload: PermissionsPayload.member(),
        ),
      );
      await app.start(tester);

      expect(find.text('New initiative'), findsOneWidget);
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();

      expect(_offered, findsNothing);
    });

    testWidgets('R19: signing in asks, once the permissions have arrived', (
      tester,
    ) async {
      final app = _App(
        member: null,
        notes: const [_forTeachers],
        permissions: const PermissionsState(
          payload: PermissionsPayload.member(),
        ),
      );
      await app.start(tester);

      await app.signIn(tester, _member);
      expect(_offered, findsNothing, reason: 'the guest base is no answer');

      app.permissions.answer(_teacher);
      await tester.pumpAndSettle();
      expect(_offered, findsOneWidget);

      await tester.tap(find.text('Later'));
      await tester.pumpAndSettle();
      app.permissions.answer(_may(const PermissionScopes(taught: [1, 2])));
      await tester.pumpAndSettle();
      expect(_offered, findsNothing, reason: 'once per start');
    });

    testWidgets('R24: when the permissions cannot be read, only the notes for '
        'everyone', (tester) async {
      await _App(
        notes: const [_forAll, _forTeachers],
        permissions: const PermissionsState(
          error: 'offline',
          unconfirmed: true,
        ),
      ).start(tester);

      expect(find.text('•  Hour and minute buttons'), findsOneWidget);
      expect(find.text('•  Class form'), findsNothing);
    });

    testWidgets('R24: when the notes cannot be read, nothing is offered or '
        'recorded', (tester) async {
      final app = _App(releases: () async => throw Exception('offline'));
      await app.start(tester);

      expect(tester.takeException(), isNull);
      expect(find.text('home'), findsOneWidget);
      expect(_offered, findsNothing);
      expect(app.store.releases, isEmpty);
    });

    testWidgets('a parent is asked about a note for parents', (tester) async {
      final app = _App(
        notes: const [_forParents],
        children: () => [
          {'token': 900100, 'name': 'Child'},
        ],
      );
      await app.start(tester);

      expect(find.text('•  Child sessions'), findsOneWidget);
    });

    testWidgets('a member without a child is not', (tester) async {
      final app = _App(notes: const [_forParents]);
      await app.start(tester);

      expect(_offered, findsNothing);
      expect(app.parents.reads, 1);
    });

    testWidgets('the children are not asked for when no note is for parents', (
      tester,
    ) async {
      final app = _App();
      await app.start(tester);

      expect(_offered, findsOneWidget);
      expect(app.parents.reads, 0);
    });

    testWidgets('R24: when the children cannot be read, the other audiences '
        'still count', (tester) async {
      await _App(
        notes: const [_forParents, _forTeachers],
        permissions: _teacher,
        children: () => throw Exception('offline'),
      ).start(tester);

      expect(find.text('•  Class form'), findsOneWidget);
      expect(find.text('•  Child sessions'), findsNothing);
    });

    testWidgets('R25: Later is remembered for that member only', (
      tester,
    ) async {
      final store = _MemoryStore()..releases[_member] = 16;
      final app = _App(store: store);
      await app.start(tester);
      expect(_offered, findsNothing);

      await app.signIn(tester, _otherMember);
      expect(_offered, findsOneWidget);
    });

    testWidgets('a newer build asks again after an older Later', (
      tester,
    ) async {
      final app = _App(store: _MemoryStore()..releases[_member] = 15);
      await app.start(tester);

      expect(_offered, findsOneWidget);
    });

    testWidgets(
      'someone who signed out before the notes arrived is not asked',
      (tester) async {
        final notes = Completer<List<Release>>();
        final app = _App(releases: () => notes.future);
        await app.start(tester);
        await app.signIn(tester, null);

        notes.complete(_list(const [_forAll]));
        await tester.pumpAndSettle();

        expect(_offered, findsNothing);
      },
    );
  });

  testWidgets('the announcement and the update are shown one at a time', (
    tester,
  ) async {
    final app = _App(check: () async => _check(announcement: _news));
    await app.start(tester);

    expect(find.text('New initiative'), findsOneWidget);
    expect(find.text('Join us.'), findsOneWidget);
    expect(_offered, findsNothing, reason: 'one at a time');

    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();

    expect(find.text('New initiative'), findsNothing);
    expect(app.store.announcement, 'a1');
    expect(_offered, findsOneWidget);
  });

  testWidgets('an announcement alone is shown once and not again', (
    tester,
  ) async {
    final app = _App(
      check: () async => _check(status: VersionStatus.ok, announcement: _news),
    );
    await app.start(tester);
    expect(find.text('New initiative'), findsOneWidget);
    await tester.tap(find.text('OK'));
    await tester.pumpAndSettle();
    expect(_offered, findsNothing, reason: 'this build is up to date');

    await _App(
      store: app.store,
      check: () async => _check(status: VersionStatus.ok, announcement: _news),
    ).start(tester);

    expect(find.text('New initiative'), findsNothing);
  });

  testWidgets('a failed fetch shows nothing and does not throw', (
    tester,
  ) async {
    await _App(check: () async => throw Exception('offline')).start(tester);

    expect(find.text('home'), findsOneWidget);
    expect(find.byType(AlertDialog), findsNothing);
  });

  testWidgets('a required update shows no alert', (tester) async {
    await _App(
      check: () async =>
          _check(status: VersionStatus.updateRequired, announcement: _news),
    ).start(tester);

    expect(find.byType(AlertDialog), findsNothing);
  });

  testWidgets('R27: a member far behind is asked, without a list when nothing '
      'is for them', (tester) async {
    await _App(
      releases: () async => [
        ..._list(const [_forTeachers]).take(1),
        const Release(
          version: '1.0.6',
          date: '2029-10-01',
          notes: [],
          builds: {'ios': 15},
        ),
      ],
    ).start(tester);

    expect(find.text('Update'), findsOneWidget);
    expect(find.textContaining('•'), findsNothing);
  });

  group('on Android from Google Play (#362)', () {
    testWidgets('AIU-R3, R4: the update downloads without the store prompt, '
        'then a restart is offered', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.available);
      await _App(play: play).start(tester);

      expect(play.downloads, 1);
      expect(_offered, findsNothing);
      expect(find.text('Update ready'), findsOneWidget);

      await tester.tap(find.text('Restart'));
      await tester.pumpAndSettle();

      expect(play.installs, 1);
    });

    testWidgets('R14: Google Play is not asked when nothing is for the '
        'member', (tester) async {
      for (final state in [
        PlayUpdateState.available,
        PlayUpdateState.downloaded,
      ]) {
        final play = _FakePlay(state: state);
        await _App(play: play, notes: const [_forTeachers]).start(tester);

        expect(play.downloads, 0);
        expect(find.byType(AlertDialog), findsNothing);
      }
    });

    testWidgets('AIU-R5: Later on the restart offer does not restart, and '
        'nothing is recorded as dismissed', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.available);
      final app = _App(play: play);
      await app.start(tester);

      await tester.tap(find.text('Later'));
      await tester.pumpAndSettle();

      expect(find.text('Update ready'), findsNothing);
      expect(play.installs, 0);
      expect(
        app.store.releases,
        isEmpty,
        reason: 'offered again on the next start',
      );
    });

    testWidgets('a downloaded update waiting from an earlier start offers the '
        'restart without downloading again', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.downloaded);
      await _App(play: play).start(tester);

      expect(play.downloads, 0);
      expect(find.text('Update ready'), findsOneWidget);
    });

    testWidgets('AIU-R8: a member who says no to Google Play sees no other '
        'update prompt', (tester) async {
      final play = _FakePlay(
        state: PlayUpdateState.available,
        outcome: PlayUpdateOutcome.cancelled,
      );
      await _App(play: play).start(tester);

      expect(play.downloads, 1);
      expect(find.byType(AlertDialog), findsNothing);
    });

    testWidgets('AIU-R6: when Google Play cannot offer the update, the '
        'store-link prompt is shown', (tester) async {
      final play = _FakePlay(state: PlayUpdateState.unavailable);
      await _App(play: play).start(tester);

      expect(play.downloads, 0);
      expect(_offered, findsOneWidget);
    });

    testWidgets('AIU-R6: when the download fails, the store-link prompt is '
        'shown', (tester) async {
      final play = _FakePlay(
        state: PlayUpdateState.available,
        outcome: PlayUpdateOutcome.unavailable,
      );
      await _App(play: play).start(tester);

      expect(_offered, findsOneWidget);
    });
  });
}
