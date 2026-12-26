import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/admin/models/feedback_item.dart';
import 'package:the_strong_rope/features/admin/models/feedback_member.dart';
import 'package:the_strong_rope/features/admin/providers/feedback_provider.dart';
import 'package:the_strong_rope/features/admin/repositories/feedback_repository.dart';
import 'package:the_strong_rope/features/admin/screens/feedback_review_screen.dart';
import 'package:the_strong_rope/features/admin/screens/record_request_screen.dart';

typedef _Sent = ({
  String clientId,
  int memberToken,
  String text,
  bool operational,
});

class _FakeRepository extends FeedbackRepository {
  List<FeedbackMember> members = const [
    FeedbackMember(token: 2341, name: 'Fatima Zehra'),
    FeedbackMember(token: 2342, name: 'Fatima Zehra'),
    FeedbackMember(token: 2343, name: ' '),
  ];
  final List<String> searches = [];
  final List<_Sent> sent = [];
  final List<FeedbackItem> items = [];
  Object? searchError;
  Object? recordError;
  Completer<void>? recordGate;

  @override
  Future<List<FeedbackMember>> searchMembers(String q) async {
    searches.add(q);
    if (searchError != null) throw searchError!;
    return members;
  }

  @override
  Future<FeedbackItem> record({
    required String clientId,
    required int memberToken,
    required String text,
    required bool operational,
  }) async {
    sent.add((
      clientId: clientId,
      memberToken: memberToken,
      text: text,
      operational: operational,
    ));
    await recordGate?.future;
    if (recordError != null) throw recordError!;
    final item = FeedbackItem(
      id: 1,
      text: text,
      createdAt: DateTime(2026, 12, 26, 10),
      sender: FeedbackSender(name: 'Fatima Zehra', token: memberToken),
      isHandled: false,
      recordedBy: const FeedbackSender(name: 'Quillon Reviewer', token: 9),
      isOperational: operational,
    );
    items.add(item);
    return item;
  }

  @override
  Future<FeedbackPage> fetchFeedback({int page = 1}) async => FeedbackPage(
    items: [...items],
    unhandledCount: items.length,
    handledCount: 0,
    page: page,
    pageSize: 50,
  );
}

final _search = find.byKey(const Key('memberSearch'));
final _text = find.byKey(const Key('requestText'));
final _record = find.byKey(const Key('recordButton'));

/// Opens the review list and, from it, the screen.
Future<void> _open(WidgetTester tester, _FakeRepository repo) async {
  final router = GoRouter(
    initialLocation: AppRoutes.adminFeedback,
    routes: [
      GoRoute(
        path: AppRoutes.adminFeedback,
        builder: (_, _) => const FeedbackReviewScreen(),
        routes: [
          GoRoute(
            path: 'record',
            builder: (_, _) => const RecordRequestScreen(),
          ),
        ],
      ),
    ],
  );
  addTearDown(router.dispose);
  tester.view
    ..physicalSize = const Size(800, 1600)
    ..devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [feedbackRepositoryProvider.overrideWithValue(repo)],
      child: MaterialApp.router(routerConfig: router),
    ),
  );
  await tester.pumpAndSettle();
  await tester.tap(find.text('Record a request'));
  await tester.pumpAndSettle();
}

Future<void> _find(WidgetTester tester, String term) async {
  await tester.enterText(_search, term);
  await tester.tap(find.byTooltip('Search'));
  await tester.pumpAndSettle();
}

Future<void> _fill(WidgetTester tester, {String text = 'A calendar'}) async {
  await _find(tester, 'fatima');
  await tester.tap(find.text('Fatima Zehra (2342)'));
  await tester.pumpAndSettle();
  await tester.enterText(_text, text);
  await tester.pumpAndSettle();
}

Future<void> _press(WidgetTester tester) async {
  await tester.tap(_record);
  await tester.pumpAndSettle();
}

bool _enabled(WidgetTester tester) =>
    tester.widget<FilledButton>(_record).onPressed != null;

void main() {
  // TC-FEEDBACK-R46-05
  testWidgets('nothing is searched until search is pressed', (tester) async {
    final repo = _FakeRepository();
    await _open(tester, repo);

    await tester.enterText(_search, ' fatima ');
    await tester.pumpAndSettle();
    expect(repo.searches, isEmpty);

    await tester.tap(find.byTooltip('Search'));
    await tester.pumpAndSettle();
    expect(repo.searches, ['fatima']);
    expect(find.text('Fatima Zehra (2341)'), findsOneWidget);
    expect(find.text('Fatima Zehra (2342)'), findsOneWidget);
    expect(find.text('No name (2343)'), findsOneWidget);
  });

  testWidgets('a search that finds nobody says so', (tester) async {
    final repo = _FakeRepository()..members = const [];
    await _open(tester, repo);

    await _find(tester, 'nobody');

    expect(find.text('No member with an account was found.'), findsOneWidget);
  });

  testWidgets('one letter is not searched, and a full list says so', (
    tester,
  ) async {
    final repo = _FakeRepository()
      ..members = [
        for (var i = 1; i <= 20; i++) FeedbackMember(token: i, name: 'Ali'),
      ];
    await _open(tester, repo);

    await _find(tester, 'a');
    expect(repo.searches, isEmpty);
    expect(find.textContaining('Type at least two letters'), findsOneWidget);

    await _find(tester, 'ali');
    expect(repo.searches, ['ali']);
    expect(find.textContaining('Only the first 20 are shown.'), findsOneWidget);

    await _find(tester, '7');
    expect(repo.searches, ['ali', '7']);
  });

  testWidgets('a refused search shows its reason and keeps the term', (
    tester,
  ) async {
    const reason = 'Too many requests. Please wait a while and try again.';
    final repo = _FakeRepository()
      ..searchError = const ApiException(reason, 429);
    await _open(tester, repo);

    await _find(tester, 'fatima');

    expect(find.text(reason), findsOneWidget);
    expect(find.text('fatima'), findsOneWidget);
  });

  // TC-FEEDBACK-R46-03
  testWidgets('the member and the button show name and number', (tester) async {
    final repo = _FakeRepository();
    await _open(tester, repo);
    await tester.enterText(_text, 'A calendar');
    await tester.pumpAndSettle();
    expect(_enabled(tester), isFalse, reason: 'no member');

    await _fill(tester);

    expect(find.text('Fatima Zehra (2342)'), findsOneWidget);
    expect(find.text('Record for Fatima Zehra (2342)'), findsOneWidget);
    expect(_enabled(tester), isTrue);
    expect(
      find.text(
        'They will get a message that quotes this text. '
        'It cannot be changed afterwards.',
      ),
      findsOneWidget,
    );

    await tester.enterText(_text, '  ');
    await tester.pumpAndSettle();
    expect(_enabled(tester), isFalse, reason: 'no text');

    await tester.enterText(_text, '😀' * 2000);
    await tester.pumpAndSettle();
    expect(_enabled(tester), isTrue, reason: 'as the server counts');
    await tester.enterText(_text, '${'😀' * 2000}x');
    await tester.pumpAndSettle();
    expect(_enabled(tester), isFalse, reason: 'too long');

    await tester.enterText(_text, 'A calendar');
    await tester.tap(find.text('Change'));
    await tester.pumpAndSettle();
    expect(_enabled(tester), isFalse, reason: 'the member was taken away');
    expect(_search, findsOneWidget);
  });

  // TC-FEEDBACK-R54-01
  testWidgets('a recorded request is in the list, with what was chosen', (
    tester,
  ) async {
    final repo = _FakeRepository();
    await _open(tester, repo);
    await _fill(tester, text: '  A calendar ');
    expect(tester.widget<Switch>(find.byType(Switch)).value, isFalse);
    await tester.tap(find.byType(Switch));
    await tester.pumpAndSettle();

    await _press(tester);

    expect(repo.sent.single.memberToken, 2342);
    expect(repo.sent.single.text, 'A calendar');
    expect(repo.sent.single.operational, isTrue);
    expect(find.byType(RecordRequestScreen), findsNothing);
    expect(find.text('Recorded. The member has been told.'), findsOneWidget);
    expect(find.text('A calendar'), findsOneWidget);
    expect(find.text('Operational'), findsOneWidget);
    expect(find.text('Record a request'), findsOneWidget);
  });

  // TC-FEEDBACK-R48-02
  testWidgets('a refusal shows its reason and keeps what was typed', (
    tester,
  ) async {
    const reason = 'This member has no account any more.';
    final repo = _FakeRepository()
      ..recordError = const ApiException(reason, 409);
    await _open(tester, repo);
    await _fill(tester);

    await _press(tester);

    expect(find.text(reason), findsOneWidget);
    expect(find.text('A calendar'), findsOneWidget);
    expect(find.text('Fatima Zehra (2342)'), findsOneWidget);
    expect(_enabled(tester), isTrue);
  });

  // TC-FEEDBACK-R50-04
  testWidgets('a retry sends the same id, and a new one after a 409', (
    tester,
  ) async {
    final repo = _FakeRepository()..recordError = const ApiException('', 0);
    await _open(tester, repo);
    await _fill(tester);

    await _press(tester);
    repo.recordError = const ApiException('Used before.', 409);
    await _press(tester);
    await _press(tester);

    final ids = repo.sent.map((s) => s.clientId).toList();
    expect(ids[1], ids[0]);
    expect(ids[2], isNot(ids[0]));
  });

  testWidgets('while it is saved nothing can be pressed or left', (
    tester,
  ) async {
    final repo = _FakeRepository()..recordGate = Completer<void>();
    await _open(tester, repo);
    await _fill(tester);

    await tester.tap(_record);
    await tester.pump();
    expect(_enabled(tester), isFalse);
    await tester.binding.handlePopRoute();
    await tester.pump();
    expect(find.byType(RecordRequestScreen), findsOneWidget);

    repo.recordGate!.complete();
    await tester.pumpAndSettle();
    expect(repo.sent, hasLength(1));
    expect(find.byType(RecordRequestScreen), findsNothing);
  });
}
