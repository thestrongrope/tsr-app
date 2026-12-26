/// Whether an update is worth offering to this member (issue 470).
///
/// Everything here is pure: the releases, the member's build and their
/// audiences go in, an offer or nothing comes out. Fetching and showing are the
/// startup alert host's job.
library;

import '../models/permissions_payload.dart';
import 'release_notes.dart';

/// Who a release note can be for. The names are the server's words.
enum Audience { everyone, students, parents, teachers, coordinators, admins }

/// The word for a note that is listed on the What's new screen and prompts
/// nobody.
const listOnly = 'list-only';

/// How far behind the recommended release a member may fall before they are
/// asked whatever the notes are for.
const _askAnywayAfter = Duration(days: 56);

/// What to offer: the recommended version, and the notes that are for this
/// member, newest release first.
class UpdateOffer {
  const UpdateOffer({required this.version, required this.notes});

  final String version;
  final List<String> notes;
}

/// The audiences of a signed-in member. A null [payload] (the server could not
/// be asked) leaves everyone, and parents when they have a linked child.
Set<Audience> audiencesOf(
  PermissionsPayload? payload, {
  required bool hasChildren,
}) {
  final scopes = payload?.scopes ?? const PermissionScopes();
  final managesEveryClass = payload?.can('classes:read') ?? false;
  return {
    Audience.everyone,
    if (scopes.enrolled.isNotEmpty) Audience.students,
    if (hasChildren) Audience.parents,
    if (scopes.taught.isNotEmpty) Audience.teachers,
    if (scopes.assigned.isNotEmpty) Audience.coordinators,
    if (scopes.gender != null || managesEveryClass) Audience.admins,
  };
}

/// The releases a member has not got yet, newest first: after
/// [installedBuild], up to [recommendedBuild].
List<Release> releasesSince({
  required List<Release> releases,
  required String platform,
  required int installedBuild,
  required int recommendedBuild,
}) {
  int buildOf(Release release) => release.builds[platform] ?? 0;
  return [
    for (final release in releases)
      if (buildOf(release) > installedBuild &&
          buildOf(release) <= recommendedBuild)
        release,
  ]..sort((a, b) => buildOf(b).compareTo(buildOf(a)));
}

/// Whether [note] is for a member with these [audiences]. No word, or a word
/// this build does not know, means everyone: a mistake must not hide a change.
bool isFor(ReleaseNote note, Set<Audience> audiences) {
  if (note.audience.contains(listOnly)) return false;
  final named = note.audience.map((word) => Audience.values.asNameMap()[word]);
  return named.isEmpty || named.any((a) => a == null || audiences.contains(a));
}

/// The update to offer, or null when nothing in it is for this member.
///
/// Null too when the list has no release for [recommendedBuild]: the offer's
/// job is to say what changed.
UpdateOffer? offerFor({
  required List<Release> releases,
  required String platform,
  required int installedBuild,
  required int recommendedBuild,
  required Set<Audience> audiences,
}) {
  final newer = releasesSince(
    releases: releases,
    platform: platform,
    installedBuild: installedBuild,
    recommendedBuild: recommendedBuild,
  );
  final recommended = newer.firstOrNull;
  if (recommended?.builds[platform] != recommendedBuild) return null;

  final notes = [
    for (final release in newer)
      for (final note in release.notes)
        if (isFor(note, audiences)) note.text,
  ];
  final installed = releasesSince(
    releases: releases,
    platform: platform,
    installedBuild: 0,
    recommendedBuild: installedBuild,
  ).firstOrNull;

  if (notes.isEmpty && !_isFarBehind(installed, recommended!)) return null;
  return UpdateOffer(version: recommended!.version, notes: notes);
}

/// More than [_askAnywayAfter] between the member's release and the recommended
/// one. A build older than every listed release is far behind; a date that
/// cannot be read is not.
bool _isFarBehind(Release? installed, Release recommended) {
  if (installed == null) return true;
  final from = DateTime.tryParse('${installed.date}T00:00:00Z');
  final to = DateTime.tryParse('${recommended.date}T00:00:00Z');
  if (from == null || to == null) return false;
  return to.difference(from) > _askAnywayAfter;
}
