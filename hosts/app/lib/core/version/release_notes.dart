import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:package_info_plus/package_info_plus.dart';

import '../constants/app_constants.dart';
import '../network/api_client.dart';

/// The release history shown from the version row in the Me tab.
///
/// The server owns the wording (`domains/platform/app_versions.json`, served by
/// the public `GET /release-notes`). The startup alert reads the same list to
/// decide whether to offer an update (`update_audience.dart`). That alert
/// swallows every failure; this screen must tell "no notes yet" (an empty list)
/// from "could not read the answer" (an exception), so [releasesFromJson]
/// throws.

/// One line of a release, and the audience words the server gave it.
class ReleaseNote {
  const ReleaseNote(this.text, {this.audience = const []});

  final String text;

  /// Empty means everyone. What the words mean: `update_audience.dart`.
  final List<String> audience;
}

/// One release: its version name, date (YYYY-MM-DD), what it changed and its
/// build number on each platform (`android`, `ios`).
class Release {
  const Release({
    required this.version,
    required this.date,
    required this.notes,
    this.builds = const {},
  });

  final String version;
  final String date;
  final List<ReleaseNote> notes;
  final Map<String, int> builds;

  /// Whether this is the release the member has installed. Matched on the
  /// version name: build numbers differ per platform and are not shown.
  bool isInstalled(String installedVersion) => version == installedVersion;
}

/// Releases from a `/release-notes` body, newest first as the server sent them.
///
/// Throws [FormatException] when the body is not `{releases: [...]}`. An entry
/// without a version is dropped, and only non-empty string notes are kept, as
/// the server does.
List<Release> releasesFromJson(dynamic body) {
  if (body is! Map || body['releases'] is! List) {
    throw const FormatException('release notes: unexpected response');
  }

  return [
    for (final entry in body['releases'] as List)
      if (entry is Map && entry['version'] is String && entry['version'] != '')
        Release(
          version: entry['version'] as String,
          date: entry['date'] is String ? entry['date'] as String : '',
          notes: _notesFrom(entry['notes'], entry['audiences']),
          builds: {
            if (entry['builds'] case final Map builds)
              for (final MapEntry(:key, :value) in builds.entries)
                if (key is String && value is int) key: value,
          },
        ),
  ];
}

/// The notes with their audiences, which the server lists beside them in the
/// same order. A list of another length cannot be matched up (or comes from a
/// server without it), so every note is then for everyone.
List<ReleaseNote> _notesFrom(dynamic notes, dynamic audiences) {
  if (notes is! List) return const [];
  final matched = audiences is List && audiences.length == notes.length;

  return [
    for (final (index, note) in notes.indexed)
      if (note is String && note.isNotEmpty)
        ReleaseNote(
          note,
          audience: [
            if (matched && audiences[index] is List)
              ...(audiences[index] as List).whereType<String>(),
          ],
        ),
  ];
}

/// The release history. Errors are left for the screen to show.
///
/// No automatic retry: Riverpod's default keeps the screen loading through
/// ten backed-off attempts, so an offline member would see a spinner and not
/// the "try again" the screen offers.
final releaseNotesProvider = FutureProvider.autoDispose<List<Release>>((
  ref,
) async {
  final body = await ApiClient().get<dynamic>(
    AppConstants.releaseNotesEndpoint,
  );
  return releasesFromJson(body);
}, retry: (retryCount, error) => null);

/// The installed version and build number, e.g. `1.1.0` and `16`.
typedef InstalledVersion = ({String version, String build});

final installedVersionProvider = FutureProvider<InstalledVersion>((ref) async {
  final info = await PackageInfo.fromPlatform();
  return (version: info.version, build: info.buildNumber);
});
