import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:patrol/patrol.dart';
import 'package:the_strong_rope/core/network/api_client.dart';

import '../harness/network_switch.dart';
import '../harness/patrol_app.dart';
import '../harness/persona_session.dart';
import '../harness/quiz_admin_elsewhere.dart';
import '../screens/competition_screen.dart';

/// Persona journey: what can go wrong while a member answers a quiz of our own
/// (#199). The end is moved earlier, the send is refused as closed, the end is
/// moved later and the same answers go through. Then a send that does not
/// arrive, and one whose reply is lost, are sent again and counted once. Relies
/// on db/synthetic/patrol-competition.sql.
void main() {
  patrolAppTest('a closed quiz and a failed send keep the answers', ($) async {
    await signInAs($, Persona.member);
    final admin = await QuizAdminElsewhere.signIn();
    await _closedAndExtended($, admin);
    await _failedSend($, admin);
  });
}

Future<void> _closedAndExtended(
  PatrolIntegrationTester $,
  QuizAdminElsewhere admin,
) async {
  await pushRoute($, '/quiz/9008/1');
  await tapKey($, 'quiz-start');
  await answer($);
  await admin.moveEnd(9008, const Duration(seconds: 5));
  await _wait($, find.text('This quiz has closed.'));
  await tapKey($, 'quiz-send');
  await still($, find.byKey(const Key('quiz-message')));
  await still($, find.byKey(const Key('quiz-time-left')));

  await admin.moveEnd(9008, const Duration(days: 1));
  await _wait($, find.textContaining('Time left:'));
  await still($, find.textContaining('Time left:'));
  expect(find.byKey(const Key('quiz-message')), findsNothing);
  await tapKey($, 'quiz-send');
  await still($, find.text('You scored 3 out of 3.'));
  await goBack($);
}

/// The screen reads the end again every 30 seconds.
Future<void> _wait(PatrolIntegrationTester $, Finder finder) async {
  for (var i = 0; i < 60 && finder.evaluate().isEmpty; i++) {
    await Future<void>.delayed(const Duration(seconds: 1));
    await $.tester.pump();
  }
  expect(finder, findsOneWidget);
}

Future<void> _failedSend(
  PatrolIntegrationTester $,
  QuizAdminElsewhere admin,
) async {
  final network = NetworkSwitch($);
  await pushRoute($, '/quiz/9009/1');
  await tapKey($, 'quiz-start');
  await answer($);
  network.cutRequests();
  await tapKey($, 'quiz-send');
  await still($, find.byKey(const Key('quiz-message')));
  await still($, find.text('Send again'));
  network.restoreRequests();
  expect(await admin.entries(9009), 0);

  // The entry arrives and its reply is lost.
  var lost = false;
  ApiClient().dio.interceptors.insert(
    0,
    InterceptorsWrapper(
      onResponse: (response, handler) {
        if (lost || !response.requestOptions.path.endsWith('/entry')) {
          return handler.next(response);
        }
        lost = true;
        handler.reject(
          DioException(
            requestOptions: response.requestOptions,
            type: DioExceptionType.connectionError,
            message: 'Patrol: reply lost',
          ),
        );
      },
    ),
  );
  await tapKey($, 'quiz-send');
  await still($, find.byKey(const Key('quiz-message')));
  expect(await admin.entries(9009), 1);
  await tapKey($, 'quiz-send');
  await still($, find.text('You scored 3 out of 3.'));
  expect(await admin.entries(9009), 1);
}
