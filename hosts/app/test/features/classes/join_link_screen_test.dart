import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/legacy.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/deep_link_provider.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/classes/models/class_join.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/join_link_screen.dart';

/// The join link screen (#815-#817): shows the class the link names; a
/// signed-out member signs in and returns to it; a signed-in member joins
/// in the app.
void main() {
  const code = 'AbCd123456';
  const open = JoinPreview(
    name: 'Aqaed Level 1',
    level: 'Miqdad',
    language: 'English',
    gender: 'Gents',
    open: true,
  );

  late ProviderContainer container;
  late _FakeRepository repository;
  late _FakeClasses classes;

  setUp(() {
    repository = _FakeRepository();
    classes = _FakeClasses();
  });

  Future<void> pump(
    WidgetTester tester, {
    required JoinPreview? preview,
    required AuthStatus status,
    bool fails = false,
  }) async {
    final router = GoRouter(
      initialLocation: '/join/$code',
      routes: [
        GoRoute(
          path: '/join/:code',
          builder: (_, state) =>
              JoinLinkScreen(code: state.pathParameters['code']!),
        ),
        GoRoute(path: '/login', builder: (_, _) => const Text('login page')),
        GoRoute(path: '/classes', builder: (_, _) => const Text('classes tab')),
      ],
    );
    container = ProviderContainer(
      overrides: [
        classesRepositoryProvider.overrideWithValue(repository),
        classesProvider.overrideWith((_) => classes),
        joinPreviewProvider(code).overrideWith((_) async {
          if (fails) throw Exception('offline');
          return preview;
        }),
        authStateProvider.overrideWith(
          (ref) => _FixedAuth(AuthState(status: status)),
        ),
      ],
    );
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
  }

  Future<void> signedInPump(WidgetTester tester) =>
      pump(tester, preview: open, status: AuthStatus.authenticated);

  testWidgets('a signed-in member sees the class and a Join button', (
    tester,
  ) async {
    await signedInPump(tester);
    expect(find.text('Aqaed Level 1'), findsOneWidget);
    expect(find.text('Miqdad · English · Gents'), findsOneWidget);
    expect(find.text('Join this class'), findsOneWidget);
    expect(find.text('Continue in the browser'), findsNothing);
  });

  testWidgets('joining calls the API with the code and shows the message', (
    tester,
  ) async {
    repository.answer = const JoinResult(
      success: true,
      message: 'Successfully joined the class!',
    );
    await signedInPump(tester);
    await tester.tap(find.text('Join this class'));
    await tester.pumpAndSettle();
    expect(repository.codes, [code]);
    expect(find.text('Successfully joined the class!'), findsOneWidget);
    expect(find.text('Join this class'), findsNothing);
    expect(classes.loads, 1);
  });

  testWidgets('already enrolled shows the server message', (tester) async {
    repository.answer = const JoinResult(
      success: false,
      message: 'You are already enrolled in this class',
    );
    await signedInPump(tester);
    await tester.tap(find.text('Join this class'));
    await tester.pumpAndSettle();
    expect(find.text('You are already enrolled in this class'), findsOneWidget);
  });

  testWidgets('after joining, Go to Classes opens the Classes tab', (
    tester,
  ) async {
    repository.answer = const JoinResult(success: true, message: 'Joined');
    await signedInPump(tester);
    await tester.tap(find.text('Join this class'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Go to Classes'));
    await tester.pumpAndSettle();
    expect(find.text('classes tab'), findsOneWidget);
  });

  testWidgets('a refusal shows the server detail and allows another try', (
    tester,
  ) async {
    repository.answer = const ApiException(
      'This class is not available for your gender',
      403,
    );
    await signedInPump(tester);
    await tester.tap(find.text('Join this class'));
    await tester.pumpAndSettle();
    expect(
      find.text('This class is not available for your gender'),
      findsOneWidget,
    );
    expect(find.text('Join this class'), findsOneWidget);
    expect(classes.loads, 0);
  });

  testWidgets('the button is disabled while the call runs', (tester) async {
    repository.gate = Completer<void>();
    repository.answer = const JoinResult(success: true, message: 'Joined');
    await signedInPump(tester);
    await tester.tap(find.text('Join this class'));
    await tester.pump();
    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    await tester.tap(find.byType(ElevatedButton), warnIfMissed: false);
    await tester.pump();
    expect(repository.codes, [code]);
    repository.gate!.complete();
    await tester.pumpAndSettle();
    expect(find.text('Joined'), findsOneWidget);
  });

  testWidgets('a signed-out member signs in and the link is kept', (
    tester,
  ) async {
    await pump(tester, preview: open, status: AuthStatus.guest);
    await tester.tap(find.text('Sign in to join'));
    await tester.pumpAndSettle();
    expect(find.text('login page'), findsOneWidget);
    expect(container.read(pendingDeepLinkProvider), '/join/$code');
  });

  testWidgets('cancelling sign-in returns to the class', (tester) async {
    await pump(tester, preview: open, status: AuthStatus.guest);
    await tester.tap(find.text('Sign in to join'));
    await tester.pumpAndSettle();
    tester.state<NavigatorState>(find.byType(Navigator).first).pop();
    await tester.pumpAndSettle();
    expect(find.text('Aqaed Level 1'), findsOneWidget);
  });

  testWidgets('a closed class says so and offers no join', (tester) async {
    await pump(
      tester,
      preview: const JoinPreview(
        name: 'Old class',
        level: '',
        language: '',
        gender: '',
        open: false,
      ),
      status: AuthStatus.authenticated,
    );
    expect(find.text('This class is not taking new members.'), findsOneWidget);
    expect(find.text('Join this class'), findsNothing);
  });

  testWidgets('a code that names no class says so, no crash', (tester) async {
    await pump(tester, preview: null, status: AuthStatus.guest);
    expect(find.textContaining('could not find this class'), findsOneWidget);
  });

  testWidgets('a failed load shows an error with Retry', (tester) async {
    await pump(tester, preview: open, status: AuthStatus.guest, fails: true);
    expect(find.text('Retry'), findsOneWidget);
  });
}

/// An auth notifier that holds a fixed state and touches no network.
class _FixedAuth extends StateNotifier<AuthState> implements AuthNotifier {
  _FixedAuth(super.state);

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

/// A repository whose join answers what the test says.
class _FakeRepository extends ClassesRepository {
  Object? answer;
  Completer<void>? gate;
  final codes = <String>[];

  @override
  Future<JoinResult> joinClass(String code) async {
    codes.add(code);
    await gate?.future;
    final result = answer;
    if (result is ApiException) throw result;
    return result as JoinResult;
  }
}

/// A class list that only counts how often it is asked to reload.
class _FakeClasses extends StateNotifier<ClassesState>
    implements ClassesNotifier {
  _FakeClasses() : super(const ClassesState());

  int loads = 0;

  @override
  Future<void> loadClasses({bool allowSaved = true}) async => loads++;

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}
