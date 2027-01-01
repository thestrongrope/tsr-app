import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/meetings/models/meeting.dart';
import 'package:the_strong_rope/features/meetings/screens/record_screen.dart';

import 'fake_meetings_repository.dart';
import 'harness.dart';

Map<String, dynamic> _tenInvited() => meetingJson(
  canRecord: true,
  people: [
    for (var i = 1; i <= 10; i++) personJson('Demo $i', number: 900000 + i),
  ],
);

Future<FakeMeetingsRepository> _open(
  WidgetTester tester,
  Map<String, dynamic> meeting, {
  Size size = const Size(360, 4000),
  double textScale = 1,
}) async {
  final repository = FakeMeetingsRepository([meeting]);
  await pumpMeetings(
    tester,
    RecordScreen(meeting: Meeting.fromJson(meeting)),
    repository,
    size: size,
    textScale: textScale,
  );
  return repository;
}

void main() {
  testWidgets('TC-R62-01 each is marked by one tap and one who came uninvited '
      'is added', (tester) async {
    final repository = await _open(tester, _tenInvited());
    await tap(tester, key('mark-900001-present'));
    await tap(tester, key('mark-900002-absent'));
    await tap(tester, key('mark-900003-excused'));
    // A second tap takes the mark away again.
    await tap(tester, key('mark-900002-absent'));

    await tap(tester, key('record-add'));
    await tester.enterText(key('add-number'), '900099');
    await tap(tester, key('add-find'));
    await tap(tester, key('add-confirm'));
    expect(find.text('Demo Visitor'), findsOneWidget);

    await tester.enterText(key('record-minutes'), 'We agreed.');
    await tap(tester, key('record-save'));
    expect(
      repository.sent.last,
      'record 1 900001:present,900002:null,900003:excused,900004:null,'
      '900005:null,900006:null,900007:null,900008:null,900009:null,'
      '900010:null,900099:present "We agreed."',
    );
  });

  testWidgets('TC-R65-01 a correction starts from what was recorded, and an '
      'uninvited person can be left out', (tester) async {
    final repository = await _open(
      tester,
      meetingJson(
        status: 'held',
        canRecord: true,
        minutes: 'Old minutes',
        people: [
          personJson('Demo One', number: 900001, mark: 'present'),
          personJson(
            'Demo Guest',
            number: 900050,
            invited: 'uninvited',
            mark: 'present',
          ),
        ],
      ),
    );
    expect(find.text('Old minutes'), findsOneWidget);
    await tap(tester, key('remove-900050'));
    await tap(tester, key('record-save'));
    expect(repository.sent, ['record 1 900001:present "Old minutes"']);
  });

  testWidgets('what was typed stays when saving fails', (tester) async {
    final repository = await _open(tester, _tenInvited());
    repository.refusal = const ApiException('No connection', 0);
    await tap(tester, key('mark-900001-present'));
    await tester.enterText(key('record-minutes'), 'Typed minutes');
    await tap(tester, key('record-save'));

    expect(find.text('Typed minutes'), findsOneWidget);
    final chip = tester.widget<ChoiceChip>(key('mark-900001-present'));
    expect(chip.selected, isTrue);
    expect(find.byType(RecordScreen), findsOneWidget);
  });

  for (final width in [360.0, 1200.0]) {
    testWidgets('recording holds at $width wide and text size 2.0', (
      tester,
    ) async {
      await _open(tester, _tenInvited(), size: Size(width, 900), textScale: 2);
      expect(tester.takeException(), isNull);
    });
  }
}
