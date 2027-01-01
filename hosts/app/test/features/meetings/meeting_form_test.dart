import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/meetings/models/meeting.dart';
import 'package:the_strong_rope/features/meetings/screens/meeting_form_screen.dart';

import 'fake_meetings_repository.dart';
import 'harness.dart';

void main() {
  testWidgets('TC-R22-01 a new meeting is sent in the phone\'s zone, with its '
      'weekly repeat', (tester) async {
    final repository = FakeMeetingsRepository([meetingJson()]);
    await pumpMeetings(
      tester,
      const MeetingFormScreen(teamId: 1, name: 'Alpha Desk'),
      repository,
    );
    expect(find.text('Time zone: Europe/London'), findsOneWidget);
    expect(key('form-leader'), findsNothing);
    await tester.enterText(key('form-place'), 'Room 2');
    await tap(tester, key('form-repeat'));
    await tap(tester, find.text('Every week').last);
    await tap(tester, key('form-save'));
    expect(repository.sent.single, startsWith('schedule '));
    for (final part in [
      'team_id: 1',
      'date: 2027-06-15',
      'time: 19:00',
      'timezone: Europe/London',
      'length_minutes: 60',
      'place: Room 2',
      'repeat: {every: weekly, until: 2027-09-15}',
    ]) {
      expect(repository.sent.single, contains(part));
    }
  });

  testWidgets('TC-R55-01 a group with no lead is refused with the sentence '
      'about HR, and what was typed stays', (tester) async {
    const sentence = 'HR must name a lead for this group before it can meet.';
    final repository = FakeMeetingsRepository([meetingJson()])
      ..refusal = const ApiException(sentence, 409);
    await pumpMeetings(
      tester,
      const MeetingFormScreen(groupId: 21, name: 'Delta Circle'),
      repository,
    );
    await tester.enterText(key('form-agenda'), 'Plan');
    await tap(tester, key('form-save'));
    expect(find.text(sentence), findsOneWidget);
    expect(find.text('Plan'), findsOneWidget);
  });

  testWidgets('TC-R57-01 a change of a repeat sends only what changed, for the '
      'dates chosen', (tester) async {
    final json = meetingJson(
      repeats: true,
      canChange: true,
      people: [personJson('Demo Twin', number: 900002)],
    );
    final repository = FakeMeetingsRepository([json]);
    await pumpMeetings(
      tester,
      MeetingFormScreen.change(meeting: Meeting.fromJson(json)),
      repository,
    );
    expect(key('form-repeat'), findsNothing);
    await tester.enterText(key('form-place'), 'Room 5');
    await tap(tester, key('form-leader'));
    await tap(tester, find.text('Demo Twin').last);
    await tap(tester, key('form-save'));
    await tap(tester, find.text('This one'));
    expect(repository.sent, [
      'change 1 {place: Room 5, led_by_number: 900002, scope: one}',
    ]);
  });

  testWidgets('a leader who is no longer among the people is still shown, and '
      'stays when something else changes', (tester) async {
    final json = {
      ...meetingJson(
        canChange: true,
        people: [personJson('Demo Twin', number: 900002)],
      ),
      'led_by': 'Demo Gone',
      'led_by_number': 900003,
    };
    final repository = FakeMeetingsRepository([json]);
    await pumpMeetings(
      tester,
      MeetingFormScreen.change(meeting: Meeting.fromJson(json)),
      repository,
    );
    expect(tester.takeException(), isNull);
    expect(find.text('Demo Gone'), findsOneWidget);
    await tester.enterText(key('form-place'), 'Room 5');
    await tap(tester, key('form-save'));
    expect(repository.sent, ['change 1 {place: Room 5, scope: one}']);
  });

  for (final width in [360.0, 1200.0]) {
    testWidgets('the form holds at $width wide and text size 2.0', (
      tester,
    ) async {
      await pumpMeetings(
        tester,
        const MeetingFormScreen(teamId: 1, name: 'Alpha Desk'),
        FakeMeetingsRepository([meetingJson()]),
        size: Size(width, 900),
        textScale: 2,
      );
      expect(tester.takeException(), isNull);
    });
  }
}
