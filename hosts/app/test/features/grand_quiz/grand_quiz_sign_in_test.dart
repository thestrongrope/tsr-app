import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/models/quiz_info.dart';
import 'package:the_strong_rope/features/grand_quiz/providers/grand_quiz_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/repositories/grand_quiz_repository.dart';
import 'package:the_strong_rope/features/grand_quiz/widgets/grand_quiz_banner.dart';

final _user = StateProvider<User?>((_) => null);

/// The API's answers while registration is open.
class _Quiz extends GrandQuizRepository {
  @override
  Future<QuizInfoResponse> getQuizInfo({
    User? currentUser,
    bool forceRefresh = false,
  }) async => QuizInfoResponse(
    success: true,
    data: QuizInfo.fromJson({
      'name': 'Grand Quiz',
      'status': currentUser == null ? 'upcoming' : 'registered',
      'message': currentUser == null
          ? 'Sign in to register.'
          : 'You are registered.',
    }),
  );
}

void main() {
  testWidgets('the banner follows a sign-in and a sign-out (issue 472)', (
    tester,
  ) async {
    final container = ProviderContainer(
      overrides: [
        currentUserProvider.overrideWith((ref) => ref.watch(_user)),
        grandQuizRepositoryProvider.overrideWithValue(_Quiz()),
      ],
    );
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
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
    await tester.pumpAndSettle();

    expect(find.text('Registration Open'), findsOneWidget);
    expect(find.text('Sign in to register.'), findsOneWidget);
    expect(find.textContaining('Registered'), findsNothing);

    container.read(_user.notifier).state = const User(
      id: 1,
      token: 900001,
      email: 'a@demo.invalid',
      name: 'Member',
      roleId: 0,
    );
    await tester.pumpAndSettle();
    expect(find.textContaining("You're Registered!"), findsOneWidget);

    container.read(_user.notifier).state = null;
    await tester.pumpAndSettle();
    expect(find.textContaining('Registered'), findsNothing);
    expect(find.text('Sign in to register.'), findsOneWidget);
  });
}
