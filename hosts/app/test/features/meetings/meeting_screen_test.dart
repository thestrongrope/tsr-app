import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/meetings/screens/meeting_screen.dart';

import 'fake_meetings_repository.dart';
import 'harness.dart';

Future<FakeMeetingsRepository> _open(
  WidgetTester tester,
  Map<String, dynamic> meeting, {
  Size size = const Size(360, 2400),
  double textScale = 1,
}) async {
  final repository = FakeMeetingsRepository([meeting]);
  await pumpMeetings(
    tester,
    const MeetingScreen(id: 1),
    repository,
    size: size,
    textScale: textScale,
  );
  return repository;
}

void main() {
  testWidgets('TC-R28-01 the time is the phone\'s, not the meeting zone\'s', (
    tester,
  ) async {
    await _open(
      tester,
      meetingJson(timezone: 'Pacific/Auckland', time: '02:00'),
    );
    final local = DateTime.utc(2027, 6, 15, 14).toLocal();
    expect(
      find.text(DateFormat('EEEE d MMMM y, h:mm a').format(local)),
      findsOneWidget,
    );
    expect(find.textContaining('2:00 AM'), findsNothing);
    expect(find.text('60 minutes'), findsOneWidget);
    expect(find.text('Room 2'), findsOneWidget);
    expect(find.text('The week ahead'), findsOneWidget);
    expect(find.text('Meeting'), findsWidgets);
  });

  testWidgets('TC-R63-01 TC-R65-01 marks of a held meeting, and no buttons '
      'for a member', (tester) async {
    await _open(
      tester,
      meetingJson(
        status: 'held',
        minutes: 'We agreed.',
        people: [
          personJson('Demo Chief', represented: true, mark: 'absent'),
          personJson(
            'Demo Deputy',
            mark: 'present',
            standsInFor: ['Demo Chief'],
          ),
          personJson('Demo Silent'),
          personJson('Demo Away', mark: 'excused'),
        ],
      ),
    );
    expect(find.text('Represented by a stand-in'), findsOneWidget);
    expect(find.text('Present'), findsOneWidget);
    expect(find.text('Stands in for Demo Chief'), findsOneWidget);
    expect(find.text('Not marked'), findsOneWidget);
    expect(find.text('Excused'), findsOneWidget);
    expect(find.text('Absent'), findsNothing);
    expect(find.text('We agreed.'), findsOneWidget);
    for (final button in ['change', 'cancel', 'record', 'add']) {
      expect(key('meeting-$button'), findsNothing);
    }
  });

  testWidgets('TC-R75-01 a cancelled meeting says so with its reason', (
    tester,
  ) async {
    await _open(
      tester,
      meetingJson(status: 'cancelled', reason: 'Public holiday'),
    );
    expect(find.text('Cancelled: Public holiday'), findsOneWidget);
    expect(find.text('Meeting, cancelled'), findsOneWidget);
  });

  testWidgets('TC-R23-01 a person is added by number after their name shows, '
      'and one is taken off', (tester) async {
    final repository = await _open(
      tester,
      meetingJson(
        canChange: true,
        people: [personJson('Demo Twin', number: 900002)],
      ),
    );
    expect(find.textContaining('900002'), findsNothing);

    await tap(tester, key('meeting-add'));
    await tester.enterText(key('add-number'), '900009');
    await tap(tester, key('add-find'));
    expect(find.text('Demo Visitor'), findsOneWidget);
    expect(repository.sent, ['look up 1 900009']);
    await tap(tester, key('add-confirm'));
    expect(repository.sent.last, 'add 1 900009');

    await tap(tester, key('remove-900002'));
    await tap(tester, find.text('Take off'));
    expect(repository.sent.last, 'remove 1 900002');
  });

  testWidgets('TC-R57-01 a repeat asks which dates to cancel, with a reason', (
    tester,
  ) async {
    final repository = await _open(
      tester,
      meetingJson(repeats: true, canCancel: true),
    );
    await tap(tester, key('meeting-cancel'));
    await tester.enterText(key('cancel-reason'), 'Holiday');
    await tester.pump();
    await tap(tester, find.text('Cancel meeting'));
    await tap(tester, find.text('This and all after it'));
    expect(repository.sent, ['cancel 1 "Holiday" following']);
  });

  testWidgets('a single meeting is cancelled without asking which, and a '
      'refusal shows its reason', (tester) async {
    final repository = await _open(tester, meetingJson(canCancel: true));
    repository.refusal = const ApiException('This meeting is cancelled.', 409);
    await tap(tester, key('meeting-cancel'));
    await tester.enterText(key('cancel-reason'), 'Holiday');
    await tester.pump();
    await tap(tester, find.text('Cancel meeting'));
    expect(find.text('This and all after it'), findsNothing);
    expect(repository.sent, ['cancel 1 "Holiday" one']);
    expect(find.text('This meeting is cancelled.'), findsOneWidget);
  });

  for (final width in [360.0, 1200.0]) {
    testWidgets('the page holds at $width wide and text size 2.0', (
      tester,
    ) async {
      await _open(
        tester,
        meetingJson(
          canChange: true,
          canCancel: true,
          canRecord: true,
          link: 'https://example.invalid/a/very/long/link/to/a/video/call',
          people: [personJson('Demo Twin With A Long Name', number: 900002)],
        ),
        size: Size(width, 900),
        textScale: 2,
      );
      expect(tester.takeException(), isNull);
    });
  }
}
