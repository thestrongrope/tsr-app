import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/models/notification_history.dart';
import 'package:the_strong_rope/features/admin/screens/notification_history_screen.dart';

/// One row as GET /notifications/history sends it.
Map<String, dynamic> _row({
  String? senderName = 'An Admin',
  String? senderEmail = 'admin@example.invalid',
  Object? criteria = const {'type': 'ALL_USERS', 'value': null},
}) => {
  'notification_id': 7,
  'title': 'Invented announcement',
  'body': 'Invented body',
  'device_count': 10,
  'success_count': 9,
  'failure_count': 1,
  'sent_at': '2026-10-20T10:00:00',
  'action_link': null,
  'sender_name': senderName,
  'sender_email': senderEmail,
  'target_audience_criteria': criteria,
  'audience_summary': 'All users',
  'audience_items': <dynamic>[],
  'recipient_count': 3,
};

List<NotificationHistory> _page(List<Map<String, dynamic>> rows) =>
    NotificationHistoryResponse.fromJson({
      'notifications': rows,
      'limit': 20,
      'offset': 0,
      'count': rows.length,
    }).notifications;

Future<void> _pumpCard(WidgetTester tester, NotificationHistory item) async {
  tester.view.physicalSize = const Size(800, 3000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MaterialApp(
      home: Scaffold(body: NotificationHistoryCard(notification: item)),
    ),
  );
}

void main() {
  test('a page holding a message without a sender still loads', () {
    final page = _page([_row(), _row(senderName: null, senderEmail: null)]);

    expect(page.map((n) => n.senderName), ['An Admin', '']);
    expect(page.last.senderEmail, '');
  });

  // The API stores the audience as the sender's app wrote it, and answers null
  // for one it cannot read and [] for an empty one.
  test('a page loads whatever shape the audience was stored in', () {
    final page = _page([
      _row(
        criteria: {
          'type': 'CLASS_LEVEL',
          'value': [2, '3', null],
        },
      ),
      _row(criteria: {'type': 'CLASS', 'class_id': 5}),
      _row(criteria: {'type': 'GENDER', 'value': <dynamic>[]}),
      _row(criteria: null),
      _row(criteria: <dynamic>[]),
    ]);

    expect(page.map((n) => n.targetAudienceCriteria.type), [
      'CLASS_LEVEL',
      'CLASS',
      'GENDER',
      '',
      '',
    ]);
    expect(page.first.targetAudienceCriteria.value, ['2', '3']);
  });

  testWidgets('a message without a sender says so, on the card and inside', (
    tester,
  ) async {
    await _pumpCard(
      tester,
      _page([_row(senderName: null, senderEmail: null)]).single,
    );
    expect(find.text('No sender name'), findsOneWidget);

    await tester.tap(find.byType(NotificationHistoryCard));
    await tester.pumpAndSettle();

    expect(find.text('SENT BY'), findsOneWidget);
    expect(find.text('No sender name'), findsNWidgets(2));
  });

  testWidgets('a card for one gender with no value is drawn', (tester) async {
    await _pumpCard(
      tester,
      _page([
        _row(criteria: {'type': 'GENDER', 'value': <dynamic>[]}),
      ]).single,
    );

    expect(tester.takeException(), isNull);
    expect(find.text('Invented announcement'), findsOneWidget);
  });
}
