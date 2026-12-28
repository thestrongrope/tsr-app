import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/core/services/app_analytics.dart';

/// The custom analytics events of the key member actions.
///
/// The rule under test is as much what is absent as what is sent: an event
/// carries a name and a few values from small fixed sets, and never anything
/// that identifies a member, a class or what somebody typed.
void main() {
  late List<(String, Map<String, Object>)> sent;

  setUp(() {
    sent = [];
    AppAnalytics.sink = (name, parameters) async =>
        sent.add((name, parameters));
  });

  tearDown(AppAnalytics.resetSink);

  test('each action sends its event with its parameters', () async {
    AppAnalytics.login(SignInMethod.google);
    AppAnalytics.registrationSubmitted();
    AppAnalytics.conductionRecorded(offline: true);
    AppAnalytics.mcqPublished(McqSource.standard);
    AppAnalytics.quizSubmitted(unansweredCount: 2);
    AppAnalytics.grandQuizOpened();
    AppAnalytics.reportOpened(Report.studentMatrix);
    AppAnalytics.reportExported(Report.conduction, 'Conduction-12.xlsx');
    AppAnalytics.studentAdded(StudentAddMethod.bulk);
    AppAnalytics.registrationDecided(RegistrationDecision.placed);
    AppAnalytics.feedbackSent(offline: false);
    AppAnalytics.search();
    AppAnalytics.libraryItemOpened(LibraryKind.video);
    AppAnalytics.notificationOpened('quiz_release');
    await pumpEventQueue();

    expect(sent.map((e) => '${e.$1} ${e.$2}'), [
      'login {method: google}',
      'registration_submitted {}',
      'conduction_recorded {offline: true}',
      'mcq_published {source: standard}',
      'quiz_submitted {unanswered_count: 2}',
      'grand_quiz_opened {}',
      'report_opened {report: student_matrix}',
      'report_exported {report: conduction, format: xlsx}',
      'student_added {method: bulk}',
      'registration_decided {decision: placed}',
      'feedback_sent {offline: false}',
      'search {}',
      'library_item_opened {kind: video}',
      'notification_opened {type: quiz_release}',
    ]);
  });

  test('an export sends the kind of file, never its name', () async {
    AppAnalytics.reportExported(
      Report.classSessions,
      'Class-sessions-4821.pdf',
    );
    AppAnalytics.reportExported(Report.registrations, 'Registrations');
    await pumpEventQueue();

    expect(sent[0].$2, {'report': 'class_sessions', 'format': 'pdf'});
    expect(sent[1].$2, {'report': 'registrations', 'format': 'other'});
  });

  test(
    'a notification type that is not a plain word is sent as "other"',
    () async {
      AppAnalytics.notificationOpened('class_4821');
      AppAnalytics.notificationOpened('someone@example.invalid');
      AppAnalytics.notificationOpened('');
      await pumpEventQueue();

      expect(sent.map((e) => e.$2['type']), ['other', 'other', 'other']);
    },
  );

  test('a failure to send never reaches the caller', () async {
    AppAnalytics.sink = (_, _) async => throw StateError('no Firebase');

    AppAnalytics.conductionRecorded(offline: false);
    await pumpEventQueue();
  });

  group('opening a screen', () {
    test('a report screen is a report_opened', () {
      _expectRouteEvent(RouteNames.adminStudentMatrix, 'report_opened', {
        'report': 'student_matrix',
      });
      _expectRouteEvent(RouteNames.adminMcqSummaryClass, 'report_opened', {
        'report': 'mcq_summary',
      });
    });

    test('an article, video or guide is a library_item_opened', () {
      _expectRouteEvent(RouteNames.articleBySlug, 'library_item_opened', {
        'kind': 'article',
      });
      _expectRouteEvent(RouteNames.videoDetail, 'library_item_opened', {
        'kind': 'video',
      });
      _expectRouteEvent(RouteNames.classGuide, 'library_item_opened', {
        'kind': 'guide',
      });
    });

    testWidgets('the observer sends the event when the screen is pushed, and '
        'nothing when the member comes back to it', (tester) async {
      final navigator = await _navigator(tester);
      sent.clear();

      navigator.push(_screen(RouteNames.adminConductionReport));
      navigator.push(_screen(RouteNames.videoDetail));
      await tester.pumpAndSettle();
      navigator.pop();
      await tester.pumpAndSettle();

      expect(sent.map((e) => '${e.$1} ${e.$2}'), [
        'report_opened {report: conduction}',
        'library_item_opened {kind: video}',
      ]);
    });

    test('any other screen sends nothing', () {
      expect(analyticsEventForRoute(RouteNames.home), isNull);
      expect(analyticsEventForRoute(null), isNull);
    });
  });
}

void _expectRouteEvent(
  String route,
  String name,
  Map<String, Object> parameters,
) {
  final event = analyticsEventForRoute(route);
  expect(event?.$1, name);
  expect(event?.$2, parameters);
}

/// A navigator with the observer, to open named screens on.
Future<NavigatorState> _navigator(WidgetTester tester) async {
  final key = GlobalKey<NavigatorState>();
  await tester.pumpWidget(
    MaterialApp(
      navigatorKey: key,
      navigatorObservers: [AppAnalyticsObserver()],
      home: const SizedBox(),
    ),
  );
  return key.currentState!;
}

Route<void> _screen(String name) => MaterialPageRoute<void>(
  settings: RouteSettings(name: name),
  builder: (_) => const SizedBox(),
);
