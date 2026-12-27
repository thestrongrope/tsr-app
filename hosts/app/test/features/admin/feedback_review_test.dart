import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/models/feedback_item.dart';
import 'package:the_strong_rope/features/admin/providers/feedback_provider.dart';
import 'package:the_strong_rope/features/admin/repositories/feedback_repository.dart';
import 'package:the_strong_rope/features/admin/screens/feedback_review_screen.dart';
import 'package:the_strong_rope/features/feedback/models/feedback_state.dart';

class _FakeFeedbackRepository extends FeedbackRepository {
  _FakeFeedbackRepository(
    this.items, {
    this.failOnMutate = false,
    this.failOnFetch = false,
    this.pageSize = 50,
    this.tellResult = TellResult.told,
    this.answer,
    this.delay = Duration.zero,
  });

  final Duration delay;

  /// What the server says it did, and the item it answers with.
  final TellResult? tellResult;
  final FeedbackItem? answer;

  /// The requests to mark handled: whether to tell, and the note.
  final List<(bool, String?)> asked = [];
  final List<String?> versions = [];

  final List<FeedbackItem> items;
  final bool failOnMutate;
  final bool failOnFetch;
  final int pageSize;
  final List<int> fetchedPages = [];

  @override
  Future<FeedbackPage> fetchFeedback({int page = 1}) async {
    if (failOnFetch) throw Exception('Fetch failed');
    fetchedPages.add(page);
    final ordered = sortFeedbackItems(items);
    return FeedbackPage(
      items: ordered.skip((page - 1) * pageSize).take(pageSize).toList(),
      unhandledCount: items.where((i) => !i.isHandled).length,
      handledCount: items.where((i) => i.isHandled).length,
      page: page,
      pageSize: pageSize,
    );
  }

  @override
  Future<HandledFeedback> markHandled(
    int id, {
    required bool tellSender,
    String? note,
    String? releasedVersion,
  }) async {
    asked.add((tellSender, note));
    versions.add(releasedVersion);
    if (delay > Duration.zero) await Future<void>.delayed(delay);
    if (failOnMutate) throw Exception('Save failed');
    final item = items.firstWhere((i) => i.id == id);
    return HandledFeedback(
      answer ??
          item.copyWith(
            isHandled: true,
            handledAt: DateTime(2026, 11, 7, 12, 0),
            handledBy: 1,
          ),
      tellResult,
    );
  }

  @override
  Future<FeedbackItem> markUnhandled(int id) async {
    if (failOnMutate) throw Exception('Save failed');
    if (delay > Duration.zero) await Future<void>.delayed(delay);
    final item = items.firstWhere((i) => i.id == id);
    return item.copyWith(
      isHandled: false,
      isStarted: false,
      clearHandled: true,
    );
  }

  @override
  Future<FeedbackItem> setStarted(int id, {required bool started}) async {
    if (delay > Duration.zero) await Future<void>.delayed(delay);
    if (failOnMutate) throw Exception('Save failed');
    return items.firstWhere((i) => i.id == id).copyWith(isStarted: started);
  }
}

/// Taps "Mark handled" on the card, which opens the question.
Future<void> _openQuestion(WidgetTester tester) async {
  await tester.tap(find.text('Mark handled'));
  await tester.pumpAndSettle();
}

/// The question's own "Mark handled" button.
final _confirm = find.descendant(
  of: find.byType(AlertDialog),
  matching: find.widgetWithText(FilledButton, 'Mark handled'),
);

final _noteField = find.byKey(const ValueKey('handle-note'));
final _versionField = find.byKey(const ValueKey('handle-version'));

Widget _wrap(FeedbackRepository repo) {
  return ProviderScope(
    overrides: [feedbackRepositoryProvider.overrideWithValue(repo)],
    child: const MaterialApp(home: FeedbackReviewScreen()),
  );
}

void main() {
  final item1 = FeedbackItem(
    id: 1,
    text: 'Typo in Arabic quiz question',
    createdAt: DateTime(2026, 11, 6, 10, 30),
    sender: const FeedbackSender(name: 'Fatima Zehra', token: 2341),
    isHandled: false,
  );

  final item2 = FeedbackItem(
    id: 2,
    text: 'App crashes on orientation change',
    createdAt: DateTime(2026, 11, 5, 8, 0),
    sender: const FeedbackSender(name: 'Former member', token: null),
    isHandled: true,
    handledAt: DateTime(2026, 11, 5, 12, 0),
    handledBy: 10,
  );

  testWidgets('displays unhandled first with sender name and member number', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap(_FakeFeedbackRepository([item1, item2])));
    await tester.pumpAndSettle();

    expect(find.text('Fatima Zehra (2341)'), findsOneWidget);
    expect(find.text('Typo in Arabic quiz question'), findsOneWidget);
    expect(find.text('1 unhandled'), findsOneWidget);
    expect(find.text('1 handled'), findsOneWidget);

    // Verify ordering: item1 (unhandled) appears before item2 (handled)
    final pos1 = tester.getTopLeft(find.text('Fatima Zehra (2341)')).dy;
    final pos2 = tester.getTopLeft(find.text('Former member')).dy;
    expect(pos1, lessThan(pos2));
  });

  testWidgets(
    'displays "Former member" without token when sender is missing or deleted',
    (tester) async {
      await tester.pumpWidget(_wrap(_FakeFeedbackRepository([item2])));
      await tester.pumpAndSettle();

      expect(find.text('Former member'), findsOneWidget);
      expect(find.textContaining('Former member ('), findsNothing);
    },
  );

  testWidgets(
    'tapping "Mark handled" moves item to handled and shows handled date',
    (tester) async {
      await tester.pumpWidget(_wrap(_FakeFeedbackRepository([item1])));
      await tester.pumpAndSettle();

      expect(find.text('1 unhandled'), findsOneWidget);
      expect(find.text('0 handled'), findsOneWidget);
      expect(find.text('Mark handled'), findsOneWidget);

      await _openQuestion(tester);
      await tester.tap(_confirm);
      await tester.pumpAndSettle();

      expect(find.text('0 unhandled'), findsOneWidget);
      expect(find.text('1 handled'), findsOneWidget);
      expect(find.text('Mark unhandled'), findsOneWidget);
      expect(find.textContaining('Handled on'), findsOneWidget);
    },
  );

  testWidgets('tapping "Mark unhandled" restores item to unhandled queue', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap(_FakeFeedbackRepository([item2])));
    await tester.pumpAndSettle();

    expect(find.text('0 unhandled'), findsOneWidget);
    expect(find.text('1 handled'), findsOneWidget);
    expect(find.text('Mark unhandled'), findsOneWidget);

    await tester.tap(find.text('Mark unhandled'));
    await tester.pumpAndSettle();

    expect(find.text('1 unhandled'), findsOneWidget);
    expect(find.text('0 handled'), findsOneWidget);
    expect(find.text('Mark handled'), findsOneWidget);
  });

  testWidgets('if saving fails, surfaces error and keeps item as it was', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(_FakeFeedbackRepository([item1], failOnMutate: true)),
    );
    await tester.pumpAndSettle();

    await _openQuestion(tester);
    await tester.tap(_confirm);
    await tester.pumpAndSettle();

    expect(find.text('Changes could not be saved'), findsOneWidget);
    // Item is restored to unhandled
    expect(find.text('Mark handled'), findsOneWidget);
    expect(find.text('1 unhandled'), findsOneWidget);
  });

  testWidgets('displays empty state when there are no items', (tester) async {
    await tester.pumpWidget(_wrap(_FakeFeedbackRepository([])));
    await tester.pumpAndSettle();

    expect(find.text('No feedback submitted yet'), findsOneWidget);
  });

  testWidgets('displays error view with retry when loading fails', (
    tester,
  ) async {
    await tester.pumpWidget(
      _wrap(_FakeFeedbackRepository([], failOnFetch: true)),
    );
    await tester.pumpAndSettle();

    expect(find.text('Retry'), findsOneWidget);
  });

  testWidgets('shows a Load more button and appends the next page', (
    tester,
  ) async {
    final items = [
      for (var i = 1; i <= 3; i++)
        FeedbackItem(
          id: i,
          text: 'Message $i',
          createdAt: DateTime(2026, 11, i, 10),
          sender: const FeedbackSender(name: 'Fatima Zehra', token: 2341),
          isHandled: false,
        ),
    ];
    final repo = _FakeFeedbackRepository(items, pageSize: 2);
    await tester.pumpWidget(_wrap(repo));
    await tester.pumpAndSettle();

    expect(find.text('3 unhandled'), findsOneWidget);
    expect(find.text('Message 3'), findsOneWidget);
    expect(find.text('Message 1'), findsNothing);

    await tester.scrollUntilVisible(
      find.text('Load more'),
      300,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.tap(find.text('Load more'));
    await tester.pumpAndSettle();

    expect(repo.fetchedPages, [1, 2]);
    expect(find.text('Message 1', skipOffstage: false), findsOneWidget);
    expect(find.text('Load more', skipOffstage: false), findsNothing);
  });

  // TC-FEEDBACK-R53-02 and R54-01
  testWidgets('a recorded item says who recorded it, also after its marks', (
    tester,
  ) async {
    Map<String, dynamic> json(int id) => {
      'id': id,
      'text': 'Request $id',
      'createdAt': '2026-12-2${id}T10:00:00',
      'isHandled': false,
      'sender': {'name': 'Fatima Zehra', 'token': 2341},
    };
    final recorded = FeedbackItem.fromJson({
      ...json(1),
      'recordedBy': {'name': 'Quillon Reviewer', 'token': 9},
      'isOperational': true,
    });
    const from = 'From WhatsApp, recorded by Quillon Reviewer';

    // An older server sends neither field.
    await tester.pumpWidget(
      _wrap(_FakeFeedbackRepository([FeedbackItem.fromJson(json(2))])),
    );
    await tester.pumpAndSettle();
    expect(find.textContaining('From WhatsApp'), findsNothing);
    expect(find.text('Operational'), findsNothing);

    await tester.pumpWidget(const SizedBox());
    await tester.pumpWidget(_wrap(_FakeFeedbackRepository([recorded])));
    await tester.pumpAndSettle();
    expect(find.text(from), findsOneWidget);
    expect(find.text('Operational'), findsOneWidget);

    await tester.tap(find.text('Start work'));
    await tester.pumpAndSettle();
    expect(find.text(from), findsOneWidget);
    await _openQuestion(tester);
    await tester.tap(_confirm);
    await tester.pumpAndSettle();
    expect(find.text('1 handled'), findsOneWidget);
    expect(find.text(from), findsOneWidget);
    expect(find.text('Operational'), findsOneWidget);
  });

  group('telling the sender (#437)', () {
    FeedbackItem item({
      bool isHandled = false,
      bool senderHasAccount = true,
      DateTime? toldAt,
      String? toldNote,
    }) => FeedbackItem(
      id: 1,
      text: 'I would like an Islamic calendar',
      createdAt: DateTime(2026, 11, 6, 10, 30),
      sender: const FeedbackSender(name: 'Fatima Zehra', token: 2341),
      isHandled: isHandled,
      handledAt: isHandled ? DateTime(2026, 11, 7, 12) : null,
      senderHasAccount: senderHasAccount,
      toldAt: toldAt,
      toldNote: toldNote,
    );

    Future<_FakeFeedbackRepository> open(
      WidgetTester tester,
      _FakeFeedbackRepository repo,
    ) async {
      await tester.pumpWidget(_wrap(repo));
      await tester.pumpAndSettle();
      await _openQuestion(tester);
      return repo;
    }

    testWidgets('the question opens with telling on and nothing sent', (
      tester,
    ) async {
      final repo = await open(tester, _FakeFeedbackRepository([item()]));

      expect(find.text('Tell the sender'), findsOneWidget);
      expect(tester.widget<Switch>(find.byType(Switch)).value, isTrue);
      expect(find.text('Add a note (optional)'), findsOneWidget);
      expect(repo.asked, isEmpty);
      expect(find.text('1 unhandled'), findsOneWidget);
    });

    testWidgets('cancelling changes nothing', (tester) async {
      final repo = await open(tester, _FakeFeedbackRepository([item()]));

      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();

      expect(repo.asked, isEmpty);
      expect(find.text('1 unhandled'), findsOneWidget);
    });

    testWidgets('the note is sent trimmed, and a blank one is none', (
      tester,
    ) async {
      for (final (typed, sent) in [
        ('  In 2.0.3. ', 'In 2.0.3.'),
        ('  ', null),
      ]) {
        final repo = await open(tester, _FakeFeedbackRepository([item()]));
        await tester.enterText(_noteField, typed);
        await tester.pump();
        await tester.tap(_confirm);
        await tester.pumpAndSettle();

        expect(repo.asked, [(true, sent)]);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('with telling off, no note is asked for or sent', (
      tester,
    ) async {
      final repo = await open(
        tester,
        _FakeFeedbackRepository([item()], tellResult: TellResult.notAsked),
      );
      await tester.enterText(_noteField, 'typed before');
      await tester.tap(find.byType(Switch));
      await tester.pumpAndSettle();
      expect(_noteField, findsNothing);

      await tester.tap(_confirm);
      await tester.pumpAndSettle();

      expect(repo.asked, [(false, null)]);
      expect(find.byType(SnackBar), findsNothing);
    });

    // An Arabic letter with its mark is one character to the reader and two to
    // the server, which counts code points.
    testWidgets('a note over 500 code points cannot be sent', (tester) async {
      await open(tester, _FakeFeedbackRepository([item()]));
      FilledButton button() => tester.widget<FilledButton>(_confirm);

      await tester.enterText(_noteField, '\u0628\u0650' * 250);
      await tester.pump();
      expect(find.text('500/500'), findsOneWidget);
      expect(button().onPressed, isNotNull);

      await tester.enterText(_noteField, '${'\u0628\u0650' * 250}\u0628');
      await tester.pump();
      expect(find.text('The note is too long'), findsOneWidget);
      expect(button().onPressed, isNull);
    });

    testWidgets('a sender with no account or told before is not offered', (
      tester,
    ) async {
      for (final (shown, message) in [
        (
          item(senderHasAccount: false),
          'This person has no account any more, so nothing will be sent.',
        ),
        (
          item(toldAt: DateTime(2026, 11, 7, 12)),
          'The sender was already told on Nov 7, 2026.',
        ),
      ]) {
        await open(tester, _FakeFeedbackRepository([shown]));
        expect(find.textContaining(message), findsOneWidget);
        expect(find.byType(Switch), findsNothing);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets('the reviewer is told what the server did', (tester) async {
      final told = item(isHandled: true, toldAt: DateTime(2026, 11, 7, 12));
      for (final (result, answer, message) in [
        (TellResult.told, told, 'Marked handled. The sender has been told.'),
        (
          TellResult.noAccount,
          item(isHandled: true),
          'Marked handled. The sender has no account any more, '
              'so nothing was sent.',
        ),
        (
          TellResult.alreadyTold,
          told,
          'Marked handled. The sender was told before, '
              'so nothing more was sent.',
        ),
        (
          TellResult.alreadyHandled,
          told,
          'This was already marked handled. The sender has been told.',
        ),
        (
          TellResult.alreadyHandled,
          item(isHandled: true),
          'This was already marked handled. The sender was not told.',
        ),
      ]) {
        await open(
          tester,
          _FakeFeedbackRepository([item()], tellResult: result, answer: answer),
        );
        await tester.tap(_confirm);
        await tester.pumpAndSettle();

        expect(find.text(message), findsOneWidget);
        await tester.pumpWidget(const SizedBox());
      }
    });

    // Handling moves the card below the unhandled ones, off the screen of a
    // long list, before the server has answered.
    testWidgets('the result is shown when the card has left the screen', (
      tester,
    ) async {
      for (final (fails, message) in [
        (false, 'Marked handled. The sender has been told.'),
        (true, 'Changes could not be saved'),
      ]) {
        final items = [
          for (var id = 1; id <= 30; id++)
            FeedbackItem(
              id: id,
              text: 'Item $id',
              createdAt: DateTime(2026, 11, 6, 10, 30),
              sender: const FeedbackSender(name: 'Fatima Zehra', token: 2341),
              isHandled: false,
            ),
        ];
        final repo = _FakeFeedbackRepository(
          items,
          failOnMutate: fails,
          delay: const Duration(milliseconds: 500),
        );
        await tester.pumpWidget(_wrap(repo));
        await tester.pumpAndSettle();
        await tester.tap(find.text('Mark handled').first);
        await tester.pumpAndSettle();
        await tester.tap(_confirm);
        await tester.pump();
        await tester.pump(const Duration(milliseconds: 600));
        await tester.pumpAndSettle();

        expect(find.text(message), findsOneWidget);
        await tester.pumpWidget(const SizedBox());
      }
    });

    testWidgets(
      'a handled card shows whether the sender was told and the note',
      (tester) async {
        await tester.pumpWidget(
          _wrap(
            _FakeFeedbackRepository([
              item(
                isHandled: true,
                toldAt: DateTime(2026, 11, 7, 12),
                toldNote: 'In 2.0.3.',
              ),
            ]),
          ),
        );
        await tester.pumpAndSettle();
        expect(
          find.textContaining('Sender told on Nov 7, 2026'),
          findsOneWidget,
        );
        expect(find.text('Note: In 2.0.3.'), findsOneWidget);

        await tester.pumpWidget(const SizedBox());
        await tester.pumpWidget(
          _wrap(_FakeFeedbackRepository([item(isHandled: true)])),
        );
        await tester.pumpAndSettle();
        expect(find.text('Sender not told'), findsOneWidget);
        expect(find.textContaining('Note:'), findsNothing);
      },
    );

    // TC-FEEDBACK-R71-01
    testWidgets('the version is sent trimmed, told or not, blank as none', (
      tester,
    ) async {
      for (final (typed, sent, tell) in [
        (' 2.0.4 ', '2.0.4', true),
        ('2.0.4', '2.0.4', false),
        ('  ', null, true),
      ]) {
        final repo = await open(tester, _FakeFeedbackRepository([item()]));
        await tester.enterText(_versionField, typed);
        if (!tell) await tester.tap(find.byType(Switch));
        await tester.pump();
        await tester.tap(_confirm);
        await tester.pumpAndSettle();

        expect(repo.versions, [sent]);
        await tester.pumpWidget(const SizedBox());
      }
    });

    // TC-FEEDBACK-R71-02
    testWidgets('a value that is not a version cannot be sent', (tester) async {
      for (final shown in [item(), item(senderHasAccount: false)]) {
        await open(tester, _FakeFeedbackRepository([shown]));
        FilledButton button() => tester.widget<FilledButton>(_confirm);

        for (final bad in ['2.0', 'v2.0.4', '2.0.4+10', '12345.0.0']) {
          await tester.enterText(_versionField, bad);
          await tester.pump();
          expect(find.text('Use a version like 2.0.4'), findsOneWidget);
          expect(button().onPressed, isNull, reason: bad);
        }
        await tester.enterText(_versionField, '2.0.4');
        await tester.pump();
        expect(find.text('Use a version like 2.0.4'), findsNothing);
        expect(button().onPressed, isNotNull);
        await tester.pumpWidget(const SizedBox());
      }
    });

    // TC-FEEDBACK-R71-03: a sender told before still gets the version.
    testWidgets('a version can be given when nothing will be sent', (
      tester,
    ) async {
      final repo = await open(
        tester,
        _FakeFeedbackRepository([item(toldAt: DateTime(2026, 11, 7, 12))]),
      );
      expect(find.textContaining('will see only “Closed”'), findsOneWidget);

      await tester.enterText(_versionField, '2.0.4');
      await tester.pump();
      expect(find.textContaining('will see only “Closed”'), findsNothing);

      await tester.tap(_confirm);
      await tester.pumpAndSettle();
      expect(repo.versions, ['2.0.4']);
    });

    // TC-FEEDBACK-R72-01
    testWidgets('a handled card shows the version', (tester) async {
      final read = FeedbackItem.fromJson({
        'id': 1,
        'isHandled': true,
        'handledAt': '2026-11-07T12:00:00',
        'releasedVersion': '2.0.4',
      });
      await tester.pumpWidget(_wrap(_FakeFeedbackRepository([read])));
      await tester.pumpAndSettle();

      expect(find.text('Released in version 2.0.4'), findsOneWidget);
      expect(
        read.copyWith(isHandled: false, clearHandled: true).releasedVersion,
        isNull,
      );
      expect(read.copyWith(isStarted: true).releasedVersion, '2.0.4');
    });

    test('the answer is read, and an older server says nothing of telling', () {
      final json = {
        'id': 1,
        'createdAt': '2026-01-06T10:00:00',
        'toldAt': '2026-01-07T10:00:00',
        'toldNote': 'n',
        'senderHasAccount': false,
      };
      final read = FeedbackItem.fromJson(json);
      expect(read.toldAt!.toUtc(), DateTime.utc(2026, 1, 7, 10));
      expect(read.toldNote, 'n');
      expect(read.senderHasAccount, isFalse);
      expect(
        read.copyWith(isHandled: false, clearHandled: true).toldAt,
        read.toldAt,
      );

      final older = FeedbackItem.fromJson({'id': 1});
      expect(older.toldAt, isNull);
      expect(older.senderHasAccount, isTrue);
      expect(TellResult.fromWire('no_account'), TellResult.noAccount);
      expect(TellResult.fromWire(null), isNull);
    });
  });

  group('FeedbackItem.copyWith', () {
    test('clearHandled removes handledAt and handledBy', () {
      final cleared = item2.copyWith(isHandled: false, clearHandled: true);
      expect(cleared.handledAt, isNull);
      expect(cleared.handledBy, isNull);
    });

    test('keeps handledAt when not asked to clear it', () {
      expect(item2.copyWith(text: 'x').handledAt, item2.handledAt);
    });
  });

  group('FeedbackNotifier marks', () {
    FeedbackItem fb(int id) => FeedbackItem(
      id: id,
      text: 'Message $id',
      createdAt: DateTime(2026, 11, id, 10),
      sender: const FeedbackSender(name: 'Fatima Zehra', token: 2341),
      isHandled: false,
    );

    test(
      'a failed toggle does not undo a later toggle of another item',
      () async {
        final repo = _GatedRepository([fb(1), fb(2)]);
        final container = ProviderContainer(
          overrides: [feedbackRepositoryProvider.overrideWithValue(repo)],
        );
        addTearDown(container.dispose);
        container.listen(feedbackNotifierProvider, (_, _) {});
        await container.read(feedbackNotifierProvider.future);
        final notifier = container.read(feedbackNotifierProvider.notifier);

        final first = notifier.markHandled(1, tellSender: false);
        final second = notifier.markHandled(2, tellSender: false);
        repo.complete(2, ok: true);
        await second;
        repo.complete(1, ok: false);
        await expectLater(first, throwsException);

        final queue = container.read(feedbackNotifierProvider).requireValue;
        expect(queue.items.firstWhere((i) => i.id == 1).isHandled, isFalse);
        expect(queue.items.firstWhere((i) => i.id == 2).isHandled, isTrue);
        expect(queue.unhandledCount, 1);
        expect(queue.handledCount, 1);
      },
    );

    test('a failed toggle leaves the data state, not an error', () async {
      final repo = _GatedRepository([fb(1)]);
      final container = ProviderContainer(
        overrides: [feedbackRepositoryProvider.overrideWithValue(repo)],
      );
      addTearDown(container.dispose);
      container.listen(feedbackNotifierProvider, (_, _) {});
      await container.read(feedbackNotifierProvider.future);

      final toggle = container
          .read(feedbackNotifierProvider.notifier)
          .markHandled(1, tellSender: false);
      repo.complete(1, ok: false);
      await expectLater(toggle, throwsException);

      expect(container.read(feedbackNotifierProvider).hasError, isFalse);
      expect(
        container.read(feedbackNotifierProvider).requireValue.unhandledCount,
        1,
      );
    });
  });

  group('states (#459)', () {
    FeedbackItem item({
      bool isHandled = false,
      bool isStarted = false,
      bool senderHasAccount = true,
      DateTime? toldAt,
      String? toldNote,
    }) => FeedbackItem(
      id: 1,
      text: 'Please sort the list by date',
      createdAt: DateTime(2026, 12, 6, 10, 30),
      sender: const FeedbackSender(name: 'Fatima Zehra', token: 2341),
      isHandled: isHandled,
      isStarted: isStarted,
      handledAt: isHandled ? DateTime(2026, 12, 7, 12) : null,
      senderHasAccount: senderHasAccount,
      toldAt: toldAt,
      toldNote: toldNote,
    );

    Future<void> open(WidgetTester tester, FeedbackRepository repo) async {
      await tester.pumpWidget(_wrap(repo));
      await tester.pumpAndSettle();
    }

    const onlyClosed = 'the member will see only “Closed”';
    const earlierNote = 'the member will see the note they were sent then';

    // TC-FEEDBACK-R56-04
    testWidgets('Start work marks the item in progress, still unhandled', (
      tester,
    ) async {
      await open(tester, _FakeFeedbackRepository([item()]));
      expect(find.text('In progress'), findsNothing);

      await tester.tap(find.text('Start work'));
      await tester.pumpAndSettle();

      expect(find.text('In progress'), findsOneWidget);
      expect(find.text('Mark handled'), findsOneWidget);
      expect(find.text('1 unhandled'), findsOneWidget);
    });

    // TC-FEEDBACK-R56-04
    testWidgets('a start that cannot be saved is undone and said', (
      tester,
    ) async {
      await open(tester, _FakeFeedbackRepository([item()], failOnMutate: true));

      await tester.tap(find.text('Start work'));
      await tester.pumpAndSettle();

      expect(find.text('Changes could not be saved'), findsOneWidget);
      expect(find.text('In progress'), findsNothing);
      expect(find.text('Start work'), findsOneWidget);
    });

    // TC-FEEDBACK-R56-05
    testWidgets('Back to received takes the mark away', (tester) async {
      await open(tester, _FakeFeedbackRepository([item(isStarted: true)]));
      expect(find.text('Start work'), findsNothing);

      await tester.tap(find.text('Back to received'));
      await tester.pumpAndSettle();

      expect(find.text('In progress'), findsNothing);
      expect(find.text('Start work'), findsOneWidget);
    });

    // TC-FEEDBACK-R56-05
    testWidgets('handling a started item never shows it as both', (
      tester,
    ) async {
      await open(
        tester,
        _FakeFeedbackRepository([
          item(isStarted: true),
        ], delay: const Duration(seconds: 1)),
      );

      await _openQuestion(tester);
      await tester.tap(_confirm);
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));

      expect(find.textContaining('Handled on'), findsOneWidget);
      expect(find.text('In progress'), findsNothing);
      await tester.pumpAndSettle(const Duration(seconds: 1));
    });

    // TC-FEEDBACK-R65-03 and R57 in the app
    testWidgets('a closed item offers no start, and reopens as received', (
      tester,
    ) async {
      await open(
        tester,
        _FakeFeedbackRepository([
          item(isHandled: true, isStarted: true),
        ], delay: const Duration(seconds: 1)),
      );
      expect(find.text('Start work'), findsNothing);
      expect(find.text('Back to received'), findsNothing);
      expect(find.text('In progress'), findsNothing);

      await tester.tap(find.text('Mark unhandled'));
      await tester.pump(const Duration(milliseconds: 500));
      expect(find.text('Start work'), findsOneWidget, reason: 'while saving');
      expect(find.text('In progress'), findsNothing);

      await tester.pump(const Duration(seconds: 1));
      await tester.pumpAndSettle();
      expect(find.text('Start work'), findsOneWidget);
      expect(find.text('In progress'), findsNothing);
    });

    testWidgets('a mark saved after the reviewer left is not said to fail', (
      tester,
    ) async {
      final repo = _FakeFeedbackRepository([
        item(),
      ], delay: const Duration(seconds: 1));
      await tester.pumpWidget(
        ProviderScope(
          overrides: [feedbackRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(
            home: Builder(
              builder: (context) => Scaffold(
                body: TextButton(
                  onPressed: () => Navigator.of(context).push(
                    MaterialPageRoute<void>(
                      builder: (_) => const FeedbackReviewScreen(),
                    ),
                  ),
                  child: const Text('open'),
                ),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Start work'));
      await tester.pump();
      tester.state<NavigatorState>(find.byType(Navigator)).pop();
      // The screen is gone after its closing animation, before the answer.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pump(const Duration(milliseconds: 1));
      expect(find.byType(FeedbackReviewScreen), findsNothing);

      await tester.pump(const Duration(seconds: 1));
      await tester.pump(const Duration(milliseconds: 100));

      expect(find.text('Changes could not be saved'), findsNothing);
    });

    // TC-FEEDBACK-R66-01
    testWidgets('the question says when the member will see only Closed', (
      tester,
    ) async {
      await open(tester, _FakeFeedbackRepository([item()]));
      await _openQuestion(tester);
      expect(find.textContaining(onlyClosed), findsOneWidget);

      await tester.enterText(_noteField, 'In 2.0.5.');
      await tester.pump();
      expect(find.textContaining(onlyClosed), findsNothing);

      await tester.tap(find.byType(Switch));
      await tester.pump();
      expect(find.textContaining(onlyClosed), findsOneWidget);
    });

    // TC-FEEDBACK-R66-02
    for (final (name, told, account, note, expected) in [
      ('told with a note', true, true, 'In 2.0.3.', earlierNote),
      ('told without a note', true, true, null, onlyClosed),
      ('no account', false, false, null, null),
      ('told, then the account went', true, false, 'In 2.0.3.', null),
    ]) {
      testWidgets('what the member will see: $name', (tester) async {
        await open(
          tester,
          _FakeFeedbackRepository([
            item(
              toldAt: told ? DateTime(2026, 12, 7) : null,
              toldNote: note,
              senderHasAccount: account,
            ),
          ]),
        );
        await _openQuestion(tester);

        for (final line in [onlyClosed, earlierNote]) {
          expect(
            find.textContaining(line),
            line == expected ? findsOneWidget : findsNothing,
          );
        }
      });
    }

    // TC-FEEDBACK-R58-02
    test('the state is read, and an older server without one still works', () {
      FeedbackState read(Map<String, dynamic> more) =>
          FeedbackItem.fromJson({'id': 1, ...more}).state;

      expect(
        read({'isHandled': false, 'state': 'in_progress'}),
        FeedbackState.inProgress,
      );
      expect(
        read({'isHandled': true, 'state': 'closed'}),
        FeedbackState.closed,
      );
      expect(read({'isHandled': true}), FeedbackState.closed);
      expect(read({'isHandled': false}), FeedbackState.received);
    });
  });
}

/// A repository whose mutations finish when the test says so.
class _GatedRepository extends FeedbackRepository {
  _GatedRepository(this.items);

  final List<FeedbackItem> items;
  final Map<int, Completer<bool>> _gates = {};

  void complete(int id, {required bool ok}) => _gates[id]!.complete(ok);

  @override
  Future<FeedbackPage> fetchFeedback({int page = 1}) async => FeedbackPage(
    items: items,
    unhandledCount: items.length,
    handledCount: 0,
    page: 1,
    pageSize: 50,
  );

  @override
  Future<HandledFeedback> markHandled(
    int id, {
    required bool tellSender,
    String? note,
    String? releasedVersion,
  }) async {
    final ok = await (_gates[id] = Completer<bool>()).future;
    if (!ok) throw Exception('Save failed');
    return HandledFeedback(
      items
          .firstWhere((i) => i.id == id)
          .copyWith(isHandled: true, handledAt: DateTime(2026, 11, 7, 12)),
      null,
    );
  }
}
