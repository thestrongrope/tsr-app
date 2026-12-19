import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// Guards `release_notes.json`, the "What's new" text Codemagic sends to both stores with a release build
/// (codemagic.yaml). A missing or malformed file would send a build for review with no notes, or fail the
/// upload after the build; this test fails first. Run from hosts/app, where the file lives.
void main() {
  // Google Play refuses release notes longer than this; the App Store allows more.
  const playLimit = 500;
  const storeLanguage = 'en-US';

  List<Map<String, dynamic>> readNotes() {
    final file = File('release_notes.json');
    expect(file.existsSync(), isTrue, reason: 'hosts/app/release_notes.json is missing');
    final decoded = jsonDecode(file.readAsStringSync()) as List<dynamic>;
    return decoded.cast<Map<String, dynamic>>();
  }

  test('the release notes have one en-US entry with text', () {
    final entries = readNotes().where((entry) => entry['language'] == storeLanguage).toList();

    expect(entries, hasLength(1));
    expect((entries.single['text'] as String).trim(), isNotEmpty);
  });

  test('every entry has a language and a text Google Play accepts', () {
    for (final entry in readNotes()) {
      expect(entry['language'], isA<String>());
      final text = entry['text'] as String;
      expect(text.trim(), isNotEmpty);
      expect(text.length, lessThanOrEqualTo(playLimit), reason: 'Google Play allows $playLimit characters');
    }
  });
}
