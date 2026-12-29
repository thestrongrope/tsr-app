import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/admin/screens/syllabus_copies_admin_screen.dart';
import 'package:the_strong_rope/features/classes/models/syllabus_copies.dart';
import 'package:the_strong_rope/features/classes/providers/syllabus_copies_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/syllabus_copies_repository.dart';
import 'package:the_strong_rope/features/classes/screens/syllabus_copies_screen.dart';

// Syllabus hard copies (issue 400): the teacher's screen and the Manage screen.

const _openRequest = CopyRequest(
  id: 7,
  classCode: 'SM2',
  level: 'SALMAN',
  teacher: 'Demo Teacher',
  subject: 'Fiqh',
  copies: 12,
  note: 'Before Friday',
  status: 'open',
  requestedBy: 'Demo Teacher',
  requestedAt: '2026-12-28T10:15:00Z',
);

const _fulfilledRequest = CopyRequest(
  id: 6,
  classCode: 'SM2',
  subject: 'Aqaid',
  copies: 1,
  status: 'fulfilled',
  requestedBy: 'Demo Teacher',
  requestedAt: '2026-12-20T10:15:00Z',
  closedBy: 'Demo Admin',
  closedAt: '2026-12-21T10:15:00Z',
  closingNote: 'Left at the hall',
);

const _items = [
  CopyItem(id: 1, subject: 'Fiqh'),
  CopyItem(id: 2, subject: 'Aqaid'),
];

/// Holds the answers in memory and records what the screens sent.
class _FakeRepository implements SyllabusCopiesRepository {
  _FakeRepository({this.items = _items, this.requests = const []});

  final List<CopyItem> items;
  final List<CopyRequest> requests;
  final List<String> sent = [];
  Object? refusal;

  void _record(String call) {
    sent.add(call);
    final error = refusal;
    if (error != null) throw error;
  }

  @override
  Future<ClassCopies> ofClass(int classId) async =>
      ClassCopies(defaultCopies: 14, items: items, requests: requests);

  @override
  Future<CopiesDesk> desk(String? status) async => CopiesDesk(
    requests: [
      for (final r in requests)
        if (status == null || r.status == status) r,
    ],
  );

  @override
  Future<void> request(
    int classId, {
    required int itemId,
    required int copies,
    required String note,
  }) async => _record('request $classId $itemId $copies "$note"');

  @override
  Future<void> cancel(int classId, int requestId) async =>
      _record('cancel $classId $requestId');

  @override
  Future<void> close(int requestId, String status, String note) async =>
      _record('close $requestId $status "$note"');
}

Future<void> _pump(
  WidgetTester tester,
  Widget screen,
  _FakeRepository repository,
) async {
  tester.view.physicalSize = const Size(800, 2000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        syllabusCopiesRepositoryProvider.overrideWithValue(repository),
      ],
      child: MaterialApp(home: screen),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _choose(WidgetTester tester, String subject) async {
  await tester.tap(find.byType(DropdownButtonFormField<int>));
  await tester.pumpAndSettle();
  await tester.tap(find.text(subject).last);
  await tester.pumpAndSettle();
}

void main() {
  const teacherScreen = SyllabusCopiesScreen(classId: 10);

  group('the answers', () {
    test('a class is read with its subjects and requests', () {
      final copies = ClassCopies.fromJson(const {
        'defaultCopies': 14,
        'items': [
          {'id': 1, 'subject': 'Fiqh'},
          {'id': 2, 'subject': 'Aqaid'},
        ],
        'requests': [
          {
            'id': 7,
            'classCode': 'SM2',
            'subject': 'Fiqh',
            'copies': 12,
            'status': 'open',
            'note': null,
            'closedBy': null,
          },
        ],
      });

      expect(copies.defaultCopies, 14);
      expect(copies.requests.single.copies, 12);
      expect(copies.requests.single.note, '');
      expect(copies.available.map((i) => i.subject), ['Aqaid']);
    });

    test('a list cut short says so, and another body is refused', () {
      expect(
        CopiesDesk.fromJson(const {'requests': [], 'complete': false}).complete,
        isFalse,
      );
      expect(() => CopiesDesk.fromJson('<html>'), throwsFormatException);
      expect(() => ClassCopies.fromJson(const {}), throwsFormatException);
    });
  });

  group("the teacher's screen", () {
    testWidgets('starts with one copy for each student and sends the request', (
      tester,
    ) async {
      final repository = _FakeRepository();
      await _pump(tester, teacherScreen, repository);
      expect(find.text('14'), findsOneWidget);
      expect(find.text('No requests yet.'), findsOneWidget);

      await _choose(tester, 'Aqaid');
      await tester.enterText(find.byKey(const ValueKey('copies-number')), '9');
      await tester.enterText(
        find.byKey(const ValueKey('copies-note')),
        ' Before Friday ',
      );
      await tester.tap(find.text('Request copies'));
      await tester.pumpAndSettle();

      expect(repository.sent, ['request 10 2 9 "Before Friday"']);
      expect(find.text('Your request was sent.'), findsOneWidget);
      expect(find.text('14'), findsOneWidget);
    });

    testWidgets('sends nothing without a subject or with a wrong number', (
      tester,
    ) async {
      final repository = _FakeRepository();
      await _pump(tester, teacherScreen, repository);

      for (final number in ['', '0', '501']) {
        await tester.enterText(
          find.byKey(const ValueKey('copies-number')),
          number,
        );
        await tester.tap(find.text('Request copies'));
        await tester.pumpAndSettle();
        expect(find.text('Enter a number from 1 to 500'), findsOneWidget);
      }

      expect(find.text('Choose a subject'), findsOneWidget);
      expect(repository.sent, isEmpty);
    });

    testWidgets('a refusal shows its reason and keeps what was typed', (
      tester,
    ) async {
      final repository = _FakeRepository()
        ..refusal = const ApiException(
          'A request for that subject is already open',
          409,
        );
      await _pump(tester, teacherScreen, repository);
      await _choose(tester, 'Fiqh');
      await tester.enterText(find.byKey(const ValueKey('copies-number')), '9');
      await tester.tap(find.text('Request copies'));
      await tester.pumpAndSettle();

      expect(
        find.text('A request for that subject is already open'),
        findsOneWidget,
      );
      expect(find.text('9'), findsOneWidget);
    });

    testWidgets('shows what became of each request; only an open one cancels', (
      tester,
    ) async {
      final repository = _FakeRepository(
        requests: const [_openRequest, _fulfilledRequest],
      );
      await _pump(tester, teacherScreen, repository);
      expect(find.text('12 copies'), findsOneWidget);
      expect(find.text('Note: Before Friday'), findsOneWidget);
      expect(find.textContaining('Fulfilled by Demo Admin on'), findsOneWidget);
      expect(find.text('Reply: Left at the hall'), findsOneWidget);
      expect(find.text('Cancel request'), findsOneWidget);

      await tester.tap(find.text('Cancel request'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Keep it'));
      await tester.pumpAndSettle();
      expect(repository.sent, isEmpty);

      await tester.tap(find.text('Cancel request'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cancel request').last);
      await tester.pumpAndSettle();
      expect(repository.sent, ['cancel 10 7']);
    });

    testWidgets('a level with no material offers no form', (tester) async {
      await _pump(tester, teacherScreen, _FakeRepository(items: const []));
      expect(
        find.text('There is no syllabus material to request for this class.'),
        findsOneWidget,
      );
      expect(find.text('Request copies'), findsNothing);
    });

    testWidgets('with every subject open it says so', (tester) async {
      await _pump(
        tester,
        teacherScreen,
        _FakeRepository(
          items: const [CopyItem(id: 1, subject: 'Fiqh')],
          requests: const [_openRequest],
        ),
      );
      expect(
        find.text('Every subject already has an open request.'),
        findsOneWidget,
      );
      expect(find.text('Request copies'), findsNothing);
    });
  });

  group('the Manage screen', () {
    const screen = SyllabusCopiesAdminScreen();

    testWidgets('names the class by its code and filters by status', (
      tester,
    ) async {
      await _pump(
        tester,
        screen,
        _FakeRepository(requests: const [_openRequest, _fulfilledRequest]),
      );
      expect(find.text('SM2 · SALMAN · Demo Teacher'), findsOneWidget);
      expect(find.text('Aqaid'), findsOneWidget);
      expect(find.text('Fulfil'), findsOneWidget);

      await tester.tap(find.widgetWithText(ChoiceChip, 'Open'));
      await tester.pumpAndSettle();
      expect(find.text('Fiqh'), findsOneWidget);
      expect(find.text('Aqaid'), findsNothing);

      await tester.tap(find.widgetWithText(ChoiceChip, 'Cancelled'));
      await tester.pumpAndSettle();
      expect(find.text('No requests here.'), findsOneWidget);
    });

    testWidgets('fulfils with a note for the teacher', (tester) async {
      final repository = _FakeRepository(requests: const [_openRequest]);
      await _pump(tester, screen, repository);
      await tester.tap(find.text('Fulfil'));
      await tester.pumpAndSettle();
      expect(find.text('SM2: Fiqh, 12 copies'), findsOneWidget);
      await tester.enterText(
        find.byKey(const ValueKey('copies-closing-note')),
        ' On the way ',
      );
      await tester.tap(find.text('Mark fulfilled'));
      await tester.pumpAndSettle();
      expect(repository.sent, ['close 7 fulfilled "On the way"']);
    });

    testWidgets('declines without a note; going back closes nothing', (
      tester,
    ) async {
      final repository = _FakeRepository(requests: const [_openRequest]);
      await _pump(tester, screen, repository);
      await tester.tap(find.text('Decline'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Back'));
      await tester.pumpAndSettle();
      expect(repository.sent, isEmpty);

      await tester.tap(find.text('Decline'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Decline request'));
      await tester.pumpAndSettle();
      expect(repository.sent, ['close 7 declined ""']);
    });

    testWidgets('a request someone else closed shows the reason', (
      tester,
    ) async {
      final repository = _FakeRepository(requests: const [_openRequest])
        ..refusal = const ApiException('That request is no longer open', 409);
      await _pump(tester, screen, repository);
      await tester.tap(find.text('Fulfil'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Mark fulfilled'));
      await tester.pumpAndSettle();
      expect(find.text('That request is no longer open'), findsOneWidget);
    });
  });
}
