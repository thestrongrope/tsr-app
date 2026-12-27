import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/legacy.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/widgets/sign_in_invite.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/feedback/models/feedback_state.dart';
import 'package:the_strong_rope/features/feedback/models/my_feedback_item.dart';
import 'package:the_strong_rope/features/feedback/providers/feedback_queue_provider.dart';
import 'package:the_strong_rope/features/feedback/repositories/feedback_repository.dart';
import 'package:the_strong_rope/features/feedback/screens/my_feedback_screen.dart';
import 'package:the_strong_rope/features/feedback/screens/send_feedback_screen.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';
import 'package:the_strong_rope/features/profile/presentation/me_screen.dart';

class _FakeRepository extends FeedbackRepository {
  _FakeRepository(this.items, {this.pageSize = 50});

  /// What the server holds, newest first. A test may change it.
  List<MyFeedbackItem> items;
  final int pageSize;

  /// The pages that fail.
  final failing = <int>{};

  @override
  Future<int> send(String clientId, String text) async {
    items = [_item(items.length + 1), ...items];
    return items.first.id;
  }

  @override
  Future<MyFeedbackList> fetchMine({int page = 1}) async {
    if (failing.contains(page)) throw Exception('Fetch failed');
    return MyFeedbackList(
      items: items.skip((page - 1) * pageSize).take(pageSize).toList(),
      total: items.length,
      page: page,
      pageSize: pageSize,
    );
  }
}

class _FixedAuth extends StateNotifier<AuthState> implements AuthNotifier {
  _FixedAuth(super.state);

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

MyFeedbackItem _item(
  int id, {
  FeedbackState state = FeedbackState.received,
  String? note,
  String? releasedVersion,
}) => MyFeedbackItem(
  id: id,
  text: 'Message $id',
  createdAt: DateTime(2026, 12, id, 10),
  state: state,
  note: note,
  releasedVersion: releasedVersion,
);

/// The two feedback screens and Me, with the app's own paths. [sent] stands in
/// for the Send feedback form where a test sends.
Future<void> _pump(
  WidgetTester tester,
  _FakeRepository repo, {
  String at = '/my-feedback',
  VoidCallback? sent,
  bool settle = true,
  AuthStatus status = AuthStatus.authenticated,
}) async {
  final router = GoRouter(
    initialLocation: at,
    routes: [
      GoRoute(path: '/me', builder: (_, _) => const MeScreen()),
      GoRoute(
        path: '/my-feedback',
        builder: (_, _) => const SignedInOnly(
          title: 'My feedback',
          message: 'Sign in to see your feedback.',
          child: MyFeedbackScreen(),
        ),
      ),
      GoRoute(
        path: '/send-feedback',
        builder: (context, _) => sent == null
            ? const SendFeedbackScreen()
            : Scaffold(
                body: TextButton(
                  onPressed: () {
                    sent();
                    context.pop();
                  },
                  child: const Text('send and go back'),
                ),
              ),
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        feedbackRepositoryProvider.overrideWithValue(repo),
        recentActionsMemberProvider.overrideWithValue(null),
        currentUserProvider.overrideWithValue(null),
        unreadNotificationCountProvider.overrideWithValue(0),
        authStateProvider.overrideWith(
          (ref) => _FixedAuth(AuthState(status: status)),
        ),
      ],
      child: MaterialApp.router(routerConfig: router),
    ),
  );
  if (settle) await tester.pumpAndSettle();
}

void main() {
  // TC-FEEDBACK-R59-04
  testWidgets('each card shows its text, date, state and only its own note', (
    tester,
  ) async {
    await _pump(
      tester,
      _FakeRepository([
        _item(3),
        _item(2, state: FeedbackState.inProgress),
        _item(1, state: FeedbackState.closed, note: 'It is in 2.0.3.'),
      ]),
    );

    for (final text in [
      'Message 3',
      'Dec 3, 2026',
      'Received',
      'Message 2',
      'Dec 2, 2026',
      'In progress',
      'Message 1',
      'Dec 1, 2026',
      'Closed',
      'TSR: It is in 2.0.3.',
    ]) {
      expect(find.text(text), findsOneWidget, reason: text);
    }
    expect(find.textContaining('TSR:'), findsOneWidget);
    expect(find.text('Load more'), findsNothing);
  });

  // TC-FEEDBACK-R72-02
  testWidgets('a card says the version it was released in, when there is one', (
    tester,
  ) async {
    await _pump(
      tester,
      _FakeRepository([
        _item(2, state: FeedbackState.closed, releasedVersion: '2.0.4'),
        _item(1, state: FeedbackState.closed),
      ]),
    );

    expect(find.text('Released in version 2.0.4'), findsOneWidget);
    expect(find.textContaining('Released in version'), findsOneWidget);
  });

  // TC-FEEDBACK-R59-02 and R62-02
  testWidgets('Load more adds the next page and shows a repeat once', (
    tester,
  ) async {
    final repo = _FakeRepository([_item(3), _item(2), _item(1)], pageSize: 2);
    await _pump(tester, repo);
    expect(find.text('Message 1'), findsNothing);

    // A new message moves Message 2 to the second page.
    repo.items = [_item(4), ...repo.items];
    await tester.tap(find.text('Load more'));
    await tester.pumpAndSettle();

    expect(find.text('Message 2'), findsOneWidget);
    expect(find.text('Message 1'), findsOneWidget);
    expect(find.text('Load more'), findsNothing);
  });

  // TC-FEEDBACK-R62-02
  testWidgets('a next page that fails keeps the items and the button', (
    tester,
  ) async {
    final repo = _FakeRepository([_item(2), _item(1)], pageSize: 1)
      ..failing.add(2);
    await _pump(tester, repo);

    await tester.tap(find.text('Load more'));
    await tester.pumpAndSettle();

    expect(find.text('Could not load more feedback'), findsOneWidget);
    expect(find.text('Message 2'), findsOneWidget);
    expect(find.text('Load more'), findsOneWidget);
  });

  // TC-FEEDBACK-R62-01
  testWidgets('a list that cannot be loaded says so and can be tried again', (
    tester,
  ) async {
    final repo = _FakeRepository([_item(1)])..failing.add(1);
    await _pump(tester, repo, settle: false);
    // At once: an automatic retry would hold a spinner here.
    await tester.pump();
    await tester.pump();

    expect(find.text('You have not sent any feedback yet.'), findsNothing);
    expect(find.text('Retry'), findsOneWidget);

    repo.failing.clear();
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();
    expect(find.text('Message 1'), findsOneWidget);
  });

  // TC-FEEDBACK-R63-01
  testWidgets('an empty list leads to Send feedback and shows what was sent', (
    tester,
  ) async {
    final repo = _FakeRepository([]);
    await _pump(tester, repo, sent: () => repo.items = [_item(1)]);
    expect(find.text('You have not sent any feedback yet.'), findsOneWidget);

    await tester.tap(find.text('Send feedback'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('send and go back'));
    await tester.pumpAndSettle();

    expect(find.text('Message 1'), findsOneWidget);
    expect(find.text('You have not sent any feedback yet.'), findsNothing);
  });

  // TC-FEEDBACK-R59-06
  testWidgets('a message just sent is there when My feedback opens again', (
    tester,
  ) async {
    await _pump(tester, _FakeRepository([]));
    await tester.tap(find.text('Send feedback'));
    await tester.pumpAndSettle();
    await tester.enterText(find.byType(TextField), 'Hello');
    await tester.tap(find.text('Send'));
    await tester.pumpAndSettle();
    expect(find.text('Received. Thank you.'), findsOneWidget);

    // Not back, but on: the first My feedback is still open below.
    await tester.tap(find.widgetWithText(TextButton, 'My feedback'));
    await tester.pumpAndSettle();

    expect(find.text('Message 1'), findsOneWidget);
  });

  // TC-FEEDBACK-R59-03
  for (final from in ['/me', '/send-feedback']) {
    testWidgets('$from opens My feedback', (tester) async {
      await _pump(tester, _FakeRepository([_item(1)]), at: from);

      if (from == '/me') {
        await tester.scrollUntilVisible(
          find.text('My feedback'),
          200,
          scrollable: find.byType(Scrollable).first,
        );
      }
      await tester.tap(find.text('My feedback'));
      await tester.pumpAndSettle();

      expect(find.text('Message 1'), findsOneWidget);
    });
  }

  // TC-FEEDBACK-R59-03
  testWidgets('a guest is asked to sign in', (tester) async {
    await _pump(
      tester,
      _FakeRepository([_item(1)]),
      status: AuthStatus.unauthenticated,
    );

    expect(find.text('Sign in to see your feedback.'), findsOneWidget);
    expect(find.text('Message 1'), findsNothing);
  });

  test('the answer of the server is read', () {
    final list = MyFeedbackList.fromJson({
      'items': [
        {
          'id': 7,
          'text': 'Hello',
          'createdAt': '2026-12-05T10:00:00',
          'state': 'closed',
          'note': 'Done.',
          'releasedVersion': '2.0.4',
        },
      ],
      'total': 51,
      'page': 1,
      'pageSize': 50,
    });

    expect(list.hasMore, isTrue);
    expect(list.items.single.state, FeedbackState.closed);
    expect(list.items.single.note, 'Done.');
    expect(list.items.single.releasedVersion, '2.0.4');
    expect(list.items.single.createdAt!.toUtc(), DateTime.utc(2026, 12, 5, 10));
  });
}
