import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/features/grand_quiz/models/quiz_info.dart';
import 'package:the_strong_rope/features/grand_quiz/providers/grand_quiz_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/widgets/grand_quiz_banner.dart';

import '../../support/broken_links.dart';

/// The live pulse repeats for ever. A member who turns animations off, and
/// the Patrol emulator, must get a still banner (no frame left scheduled).
void main() {
  Future<void> pumpBanner(
    WidgetTester tester, {
    required bool reduceMotion,
    Map<String, dynamic>? quiz,
    List<String>? opened,
  }) {
    return tester.pumpWidget(
      ProviderScope(
        overrides: [
          grandQuizProvider.overrideWith((ref) => _LiveQuiz(quiz ?? _grand)),
        ],
        child: MediaQuery(
          data: MediaQueryData(disableAnimations: reduceMotion),
          child: MaterialApp(
            home: Scaffold(
              body: SingleChildScrollView(
                child: GrandQuizBanner(open: (url) async => opened?.add(url)),
              ),
            ),
          ),
        ),
      ),
    );
  }

  testWidgets('a live quiz says LIVE once and its button is the quiz link', (
    tester,
  ) async {
    await pumpBanner(tester, reduceMotion: true);
    await tester.pump();

    expect(find.text('LIVE'), findsOneWidget);
    expect(find.text('Quiz Link'), findsOneWidget);
  });

  testWidgets('a link that cannot be opened says so', (tester) async {
    breakLinks(tester);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [grandQuizProvider.overrideWith((ref) => _LiveQuiz(_grand))],
        child: const MediaQuery(
          data: MediaQueryData(disableAnimations: true),
          child: MaterialApp(
            home: Scaffold(
              body: SingleChildScrollView(child: GrandQuizBanner()),
            ),
          ),
        ),
      ),
    );
    await tester.pump();
    await tester.tap(find.text('Quiz Link'));
    await tester.pump();

    expect(find.textContaining("Couldn't open the link"), findsOneWidget);
  });

  for (final status in ['live', 'upcoming']) {
    testWidgets('signed out, the button of a quiz that is $status leads to '
        'the sign-in screen', (tester) async {
      final opened = <String>[];
      final router = GoRouter(
        routes: [
          GoRoute(
            path: '/',
            builder: (_, _) => Scaffold(
              body: SingleChildScrollView(
                child: GrandQuizBanner(open: (url) async => opened.add(url)),
              ),
            ),
          ),
          GoRoute(path: '/login', builder: (_, _) => const Text('login')),
        ],
      );
      addTearDown(router.dispose);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            grandQuizProvider.overrideWith(
              (ref) => _LiveQuiz({
                'status': status,
                'youtube_url': 'https://youtube.invalid',
                'auth': {'method': 'none'},
              }),
            ),
          ],
          child: MediaQuery(
            data: const MediaQueryData(disableAnimations: true),
            child: MaterialApp.router(routerConfig: router),
          ),
        ),
      );
      await tester.pump();

      await tester.tap(find.text('Sign in to take part'));
      await tester.pumpAndSettle();

      expect(find.text('login'), findsOneWidget);
      expect(opened, isEmpty);
    });
  }

  group('a mega quiz', () {
    testWidgets('each episode that has a form opens its own, prefilled', (
      tester,
    ) async {
      final opened = <String>[];
      await pumpBanner(
        tester,
        reduceMotion: true,
        quiz: _mega(),
        opened: opened,
      );
      await tester.pump();

      await tester.tap(find.bySemanticsLabel('Open the quiz of episode 1'));
      await tester.pump();

      expect(opened, ['https://forms.invalid/F1?t=1']);
    });

    testWidgets('an episode that has not started cannot be opened', (
      tester,
    ) async {
      await pumpBanner(tester, reduceMotion: true, quiz: _mega());
      await tester.pump();

      expect(find.bySemanticsLabel('Open the quiz of episode 2'), findsOne);
      expect(find.bySemanticsLabel('Open the quiz of episode 3'), findsNothing);
    });

    testWidgets('a member the quiz leaves out is offered no episode', (
      tester,
    ) async {
      await pumpBanner(
        tester,
        reduceMotion: true,
        quiz: _mega()..['can_take_part'] = false,
      );
      await tester.pump();

      expect(find.bySemanticsLabel(RegExp('Open the quiz of')), findsNothing);
    });
  });

  testWidgets('with animations off the live banner stands still', (
    tester,
  ) async {
    await pumpBanner(tester, reduceMotion: true);
    await tester.pump();

    expect(find.text('LIVE'), findsWidgets);
    expect(tester.binding.hasScheduledFrame, isFalse);
  });

  // iOS never sets disableAnimations: Reduce Motion arrives only as an
  // accessibility feature (the iOS Patrol simulator turns it on).
  testWidgets('with iOS Reduce Motion on the live banner stands still', (
    tester,
  ) async {
    tester.platformDispatcher.accessibilityFeaturesTestValue =
        const FakeAccessibilityFeatures(reduceMotion: true);
    addTearDown(tester.platformDispatcher.clearAccessibilityFeaturesTestValue);

    await pumpBanner(tester, reduceMotion: false);
    await tester.pump();

    expect(find.text('LIVE'), findsWidgets);
    expect(tester.binding.hasScheduledFrame, isFalse);
  });

  testWidgets('with animations on the live banner still pulses', (
    tester,
  ) async {
    await pumpBanner(tester, reduceMotion: false);
    await tester.pump();

    expect(tester.binding.hasScheduledFrame, isTrue);
  });
}

const _grand = <String, dynamic>{
  'auth': {'method': 'firebase'},
  'status': 'live',
  'name': 'Grand Quiz',
  'episodes': {
    'total': 1,
    'current_episode': 1,
    'list': [
      {'id': 1, 'number': 1, 'status': 'live', 'form_id': 'FORM1'},
    ],
  },
};

/// Episode 1 has ended, 2 is live and 3 has not started.
Map<String, dynamic> _mega() => {
  'auth': {'method': 'firebase'},
  'type': 'mega',
  'status': 'live',
  'name': 'Mega Quiz',
  'youtube_url': 'https://youtube.invalid',
  'episodes': {
    'total': 3,
    'current_episode': 2,
    'next_episode': 3,
    'list': [
      for (final (number, status) in [(1, 'ended'), (2, 'live')])
        {
          'id': number,
          'number': number,
          'status': status,
          'participation': {
            'form_id': 'F$number',
            'form_base_url': 'https://forms.invalid/F$number?t=1',
          },
          'form_id': 'F$number',
        },
      {'id': 3, 'number': 3, 'status': 'upcoming'},
    ],
  },
};

class _LiveQuiz extends StateNotifier<GrandQuizState>
    implements GrandQuizNotifier {
  _LiveQuiz(Map<String, dynamic> quiz)
    : super(GrandQuizState(quizInfo: QuizInfo.fromJson(quiz)));

  @override
  Future<void> loadQuizInfo({bool forceRefresh = false}) async {}

  @override
  Future<void> refresh() async {}

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
