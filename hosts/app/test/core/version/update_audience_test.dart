import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/core/permissions/capabilities_updates.dart';
import 'package:the_strong_rope/core/version/release_notes.dart';
import 'package:the_strong_rope/core/version/update_audience.dart';

/// Who a release is worth offering to (issue 470, APPVER-R17 to R27).
void main() {
  Release release(
    int build,
    List<ReleaseNote> notes, {
    String date = '2030-02-01',
  }) => Release(
    version: 'v$build',
    date: date,
    notes: notes,
    builds: {'ios': build},
  );

  const forAll = ReleaseNote('all');
  const forTeachers = ReleaseNote('teachers', audience: ['teachers']);
  const forAdmins = ReleaseNote('admins', audience: ['admins']);
  const small = ReleaseNote('small', audience: ['list-only']);

  UpdateOffer? offer(
    List<Release> releases, {
    int installed = 31,
    int recommended = 32,
    Set<Audience> audiences = const {Audience.everyone},
  }) => offerFor(
    releases: releases,
    platform: 'ios',
    installedBuild: installed,
    recommendedBuild: recommended,
    audiences: audiences,
  );

  const teacher = {Audience.everyone, Audience.teachers};

  Set<Audience> audiencesOf(
    PermissionsPayload? payload, {
    required bool hasChildren,
  }) => Capabilities.of(
    payload: payload,
    classes: null,
  ).updateAudiences(hasChildren: hasChildren);

  group('audiencesOf', () {
    PermissionsPayload payload({
      PermissionScopes scopes = const PermissionScopes(),
      List<String> permissions = const ['classes:read:enrolled'],
    }) => PermissionsPayload(
      version: 5,
      permissions: permissions,
      scopes: scopes,
      issuedAt: 'x',
    );

    test('each group is recognised, beside everyone', () {
      Set<Audience> of(PermissionScopes scopes) =>
          audiencesOf(payload(scopes: scopes), hasChildren: false);

      expect(of(const PermissionScopes()), {Audience.everyone});
      expect(of(const PermissionScopes(enrolled: [1])), {
        Audience.everyone,
        Audience.students,
      });
      expect(of(const PermissionScopes(taught: [1])), teacher);
      expect(of(const PermissionScopes(assigned: [1])), {
        Audience.everyone,
        Audience.coordinators,
      });
      expect(of(const PermissionScopes(gender: 2)), {
        Audience.everyone,
        Audience.admins,
      });
    });

    test('a member who manages every class is an admin', () {
      final audiences = audiencesOf(
        payload(permissions: ['classes:read:all']),
        hasChildren: false,
      );
      expect(audiences, {Audience.everyone, Audience.admins});
    });

    test('someone who teaches, attends and has a child is all three', () {
      final audiences = audiencesOf(
        payload(
          scopes: const PermissionScopes(taught: [1], enrolled: [2]),
        ),
        hasChildren: true,
      );
      expect(audiences, {
        Audience.everyone,
        Audience.students,
        Audience.parents,
        Audience.teachers,
      });
    });

    test('no permissions leaves everyone', () {
      expect(audiencesOf(null, hasChildren: false), {Audience.everyone});
    });
  });

  group('offerFor', () {
    test('R19, R21: only the notes that are for the member', () {
      final releases = [
        release(32, const [forAll, forTeachers, forAdmins, small]),
        release(31, const []),
      ];

      expect(offer(releases, audiences: teacher)?.notes, ['all', 'teachers']);
      expect(offer(releases)?.notes, ['all']);
      expect(offer(releases)?.version, 'v32');
    });

    test('R19: nothing for the member, no offer', () {
      final releases = [
        release(32, const [forTeachers, forAdmins]),
        release(31, const []),
      ];
      expect(offer(releases), isNull);
    });

    test('R17: a list-only note prompts nobody', () {
      final releases = [
        release(32, const [small]),
        release(31, const []),
      ];
      expect(offer(releases, audiences: Audience.values.toSet()), isNull);
    });

    test('R18: an unknown word means everyone', () {
      final releases = [
        release(32, const [
          ReleaseNote('a', audience: ['wizards']),
          ReleaseNote('b', audience: ['teachers', 'wizards']),
        ]),
        release(31, const []),
      ];
      expect(offer(releases)?.notes, ['a', 'b']);
    });

    test('R20: a skipped release counts, newest first; the installed one and '
        'later ones do not', () {
      final releases = [
        release(31, const [ReleaseNote('installed')]),
        release(32, const [forTeachers]),
        release(34, const [ReleaseNote('not out yet')]),
        release(33, const [forAdmins, ReleaseNote('newest')]),
      ];

      final due = offer(releases, recommended: 33, audiences: teacher);

      expect(due?.version, 'v33');
      expect(due?.notes, ['newest', 'teachers']);
    });

    test('a list without the recommended release offers nothing', () {
      final releases = [
        release(32, const [forAll]),
        release(31, const []),
      ];
      expect(offer(releases, recommended: 33), isNull);
      expect(offer(const []), isNull);
    });

    test('another platform\'s build does not count', () {
      const android = Release(
        version: 'v32',
        date: '2030-02-01',
        notes: [forAll],
        builds: {'android': 32},
      );
      expect(offer(const [android]), isNull);
    });
  });

  group('R27: far behind the recommended release', () {
    List<Release> releases(String installedDate) => [
      release(32, const [forTeachers], date: '2030-03-01'),
      release(31, const [], date: installedDate),
    ];

    test('56 days is not yet far, 57 is', () {
      expect(offer(releases('2030-01-04')), isNull);
      expect(offer(releases('2030-01-03'))?.notes, isEmpty);
    });

    test('a build between two releases counts from the one before it', () {
      final list = releases('2030-01-03');
      expect(offer(list, installed: 30), isNotNull);
      final recent = [
        release(33, const [forTeachers], date: '2030-03-01'),
        release(30, const [], date: '2030-02-20'),
      ];
      expect(offer(recent, installed: 31, recommended: 33), isNull);
    });

    test('a build older than every listed release is far behind', () {
      expect(offer(releases('2030-02-28'), installed: 20), isNotNull);
    });

    test('a date that cannot be read is not far behind', () {
      expect(offer(releases('')), isNull);
    });
  });
}
