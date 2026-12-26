import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/features/grand_quiz/models/quiz_info.dart';
import 'package:the_strong_rope/features/grand_quiz/providers/grand_quiz_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/widgets/grand_quiz_banner.dart';

/// The live pulse repeats for ever. A member who turns animations off, and
/// the Patrol emulator, must get a still banner (no frame left scheduled).
void main() {
  Future<void> pumpBanner(WidgetTester tester, {required bool reduceMotion}) {
    return tester.pumpWidget(
      ProviderScope(
        overrides: [grandQuizProvider.overrideWith((ref) => _LiveQuiz())],
        child: MediaQuery(
          data: MediaQueryData(disableAnimations: reduceMotion),
          child: const MaterialApp(
            home: Scaffold(
              body: SingleChildScrollView(child: GrandQuizBanner()),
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

class _LiveQuiz extends StateNotifier<GrandQuizState>
    implements GrandQuizNotifier {
  _LiveQuiz()
    : super(
        GrandQuizState(
          quizInfo: QuizInfo.fromJson(const {
            'status': 'live',
            'name': 'Grand Quiz',
            'episodes': {
              'total': 1,
              'current_episode': 1,
              'list': [
                {'id': 1, 'number': 1, 'status': 'live', 'form_id': 'FORM1'},
              ],
            },
          }),
        ),
      );

  @override
  Future<void> loadQuizInfo({bool forceRefresh = false}) async {}

  @override
  Future<void> refresh() async {}

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
