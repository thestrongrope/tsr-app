import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';

import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../screens/competition_screen.dart';

/// Persona journey: what preparing a quiz of our own (#199) refuses, asks and
/// keeps, as the quiz admin sees it. Writes quizzes in testing only; the lane
/// is reset before each run.
void main() {
  patrolAppTest('preparing a quiz: refusals, removal, end date and copy', (
    $,
  ) async {
    await signInAs($, Persona.superAdmin);
    await openQuizAdmin($);
    await _grandCases($);
    await _megaCases($);
    await _copyCase($);
  });
}

const _grand = 'Cases Grand quiz';
const _registration = 'Set the day registration opens.';
const _start = 'Set when the quiz starts.';
const _end = 'Set when the quiz ends.';
const _question = 'Add at least one question.';
const _prize = 'Add at least one prize.';

void _expectMissing(List<String> lines) {
  for (final line in [_registration, _start, _end, _question, _prize]) {
    expect(
      find.text(line),
      lines.contains(line) ? findsOneWidget : findsNothing,
      reason: line,
    );
  }
}

Finder get _missing => find.byKey(const Key('competition-missing'));

/// Saves, and waits until the server has taken it.
Future<void> _save(PatrolIntegrationTester $) async {
  await tapKey($, 'competition-save');
  await show($, find.text('Saved.'));
}

Future<void> _grandCases(PatrolIntegrationTester $) async {
  // a: a new quiz lists what is missing; a save that fills one shortens it.
  await tapKey($, 'competition-new-grand');
  _expectMissing([_registration, _start, _end, _question, _prize]);
  await still($, _missing);
  await typeInto($, 'competition-title', _grand);
  await typeInto($, 'competition-registration', '2027-01-01 09:00');
  await _save($);
  _expectMissing([_start, _end, _question, _prize]);
  await still($, _missing);

  // c: a question without a correct option is not saved.
  await tapKey($, 'competition-questions-0');
  await typeQuestion($, mark: false);
  await tapKey($, 'question-save');
  await still($, find.text('Question 1: mark the correct option.'));
  await goBack($);
  await show($, find.text('Questions (0)'));

  // b: a quiz that starts after its end is refused.
  await addPrize($);
  await typeInto($, 'competition-start-0', '2027-01-03 21:00');
  await typeInto($, 'competition-ends', '2027-01-02 22:00');
  await tapKey($, 'competition-save');
  await still($, find.text('The quiz must start before it ends.'));
  _expectMissing([_start, _end, _question, _prize]);

  // The same quiz saved with its start before its end, for the copy below.
  await typeInto($, 'competition-start-0', '2027-01-02 21:00');
  await _save($);
  _expectMissing([_question]);
  await tapKey($, 'competition-questions-0');
  await typeQuestion($);
  await tapKey($, 'question-save');
  await show($, find.text('Saved.'));
  await goBack($);
  await show($, find.text('Questions (1)'));
  await goBack($);
}

Future<void> _megaCases(PatrolIntegrationTester $) async {
  await tapKey($, 'competition-new-mega');
  await typeInto($, 'competition-title', 'Cases Mega quiz');
  await typeInto($, 'competition-ends', '2027-02-10 21:00');
  await tapKey($, 'competition-add-episode');
  await typeInto($, 'competition-start-0', '2027-02-02 21:00');
  await typeInto($, 'competition-start-1', '2027-02-03 21:00');

  // d: a minimum higher than the number of episodes is refused.
  await typeInto($, 'competition-minimum', '3');
  await tapKey($, 'competition-save');
  await still(
    $,
    find.text(
      'Episodes to pass for the overall prizes must be between 1 and 2.',
    ),
  );

  // e: three episodes, the second with a question.
  await typeInto($, 'competition-minimum', '');
  await tapKey($, 'competition-add-episode');
  await typeInto($, 'competition-start-2', '2027-02-04 21:00');
  await _save($);
  await tapKey($, 'competition-questions-1');
  await typeQuestion($);
  await tapKey($, 'question-save');
  await show($, find.text('Saved.'));
  await goBack($);
  await show($, find.text('Questions (1)'));
  await _removeEpisodeCase($);

  // f: a changed end is what the list shows.
  await typeInto($, 'competition-ends', '2027-02-12 20:30');
  await _save($);
  await goBack($);
  await still($, find.textContaining('Ends 2027-02-12 20:30 India time'));
  expect(find.textContaining('Ends 2027-02-10 21:00'), findsNothing);
}

Future<void> _removeEpisodeCase(PatrolIntegrationTester $) async {
  final asks = find.textContaining('Episode 2 has 1 question.');
  await tapKey($, 'competition-remove-episode-1');
  await still($, asks);
  await $('Cancel').tap();
  await settle($);
  expect(asks, findsNothing);
  expect(fieldText($, 'competition-start-1'), '2027-02-03 21:00');
  await still($, find.text('Questions (1)'));

  await tapKey($, 'competition-remove-episode-1');
  await tapKey($, 'competition-confirm');
  await _save($);
  expect(find.byKey(const Key('competition-start-2')), findsNothing);
  expect(fieldText($, 'competition-start-1'), '2027-02-04 21:00');
  expect(find.text('Questions (1)'), findsNothing);
  await still($, find.byKey(const Key('competition-start-1')));
}

/// g: the copy has the title and prizes, and no dates and no questions.
Future<void> _copyCase(PatrolIntegrationTester $) async {
  final tile = find.ancestor(
    of: find.text(_grand),
    matching: find.byType(ListTile),
  );
  await show($, tile);
  await $.tester.tap(
    find.descendant(of: tile, matching: find.byTooltip('Copy')),
  );
  await settle($);

  await show($, find.byKey(const Key('competition-title')));
  expect(fieldText($, 'competition-title'), _grand);
  _expectMissing([_registration, _start, _end, _question]);
  await still($, _missing);
  for (final key in [
    'competition-registration',
    'competition-start-0',
    'competition-ends',
    'competition-leaves',
  ]) {
    await show($, find.byKey(Key(key)));
    expect(fieldText($, key), isEmpty, reason: key);
  }
  await still($, find.byKey(const Key('competition-registration')));
  await show($, find.byKey(const Key('competition-prize-label-0')));
  expect(fieldText($, 'competition-prize-label-0'), 'First');
  expect(fieldText($, 'competition-prize-winners-0'), '2');
  expect(find.text('Questions (0)'), findsOneWidget);
  await still($, find.byKey(const Key('competition-add-prize')));
}
