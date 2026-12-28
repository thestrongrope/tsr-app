import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/version/startup_alert.dart';
import 'package:the_strong_rope/core/version/version_gate.dart';

/// When the team's announcement is due (#519).
void main() {
  const news = Announcement(
    id: 'a1',
    title: 'New initiative',
    body: 'Join us.',
  );

  Announcement? due({
    VersionStatus status = VersionStatus.ok,
    Announcement? announcement = news,
    String? dismissedId,
  }) => dueAnnouncement(
    status: status,
    announcement: announcement,
    dismissedId: dismissedId,
  );

  test('an announcement is due until its id is dismissed', () {
    expect(due()?.id, 'a1');
    expect(due(dismissedId: 'a1'), isNull);
  });

  test('a different announcement id shows again', () {
    expect(due(dismissedId: 'older')?.id, 'a1');
  });

  test('no announcement is nothing to show', () {
    expect(due(announcement: null), isNull);
    expect(due(announcement: null, dismissedId: 'a1'), isNull);
  });

  test('a required update shows no alert at all', () {
    expect(due(status: VersionStatus.updateRequired), isNull);
  });
}
