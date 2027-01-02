import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/features/admin/models/standard_mcqs.dart';
import 'package:the_strong_rope/features/admin/providers/standard_mcqs_provider.dart';
import 'package:the_strong_rope/features/home/models/pending_mcq.dart';
import 'package:the_strong_rope/features/home/presentation/widgets/pending_forms_reminder.dart';
import 'package:the_strong_rope/features/home/providers/pending_forms_provider.dart';

import '../admin/mcq_fakes.dart';

Future<void> _pump(
  WidgetTester tester,
  FakeMcqRepository repo, {
  bool reviewer = true,
}) async {
  final payload = PermissionsPayload.fromJson({
    'permissions': [if (reviewer) 'standard-mcqs:review:all'],
    'scopes': <String, dynamic>{},
    'navigation': <String, dynamic>{},
  });
  final router = GoRouter(
    routes: [
      GoRoute(
        path: '/',
        builder: (_, _) => const Scaffold(body: PendingFormsReminder()),
      ),
      GoRoute(
        path: '/standard-mcqs/reviews',
        builder: (_, _) => const Text('the list of MCQs to check'),
      ),
    ],
  );
  addTearDown(router.dispose);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        standardMcqsRepositoryProvider.overrideWithValue(repo),
        pendingFormsProvider.overrideWith((ref) => PendingReminders.none),
        capabilitiesProvider.overrideWithValue(
          Capabilities.of(payload: payload, classes: const []),
        ),
      ],
      child: MaterialApp.router(routerConfig: router),
    ),
  );
  await tester.pumpAndSettle();
}

McqReviews _waiting(int toCheck) =>
    McqReviews(toCheck: toCheck, toDraft: 3, items: const []);

void main() {
  testWidgets('TC-MCQT-R20-01 Home says how many MCQs are to check and opens '
      'the list', (tester) async {
    await _pump(tester, FakeMcqRepository()..reviews = _waiting(2));

    await tester.tap(find.text('2 standard MCQs to check'));
    await tester.pumpAndSettle();

    expect(find.text('the list of MCQs to check'), findsOneWidget);
  });

  testWidgets('TC-MCQT-R20-01 Home says nothing at none', (tester) async {
    await _pump(tester, FakeMcqRepository()..reviews = _waiting(0));

    expect(find.byType(ListTile), findsNothing);
  });

  testWidgets('Home says nothing when the call fails', (tester) async {
    await _pump(
      tester,
      FakeMcqRepository()..refusal = const ApiException('Not now.', 500),
    );

    expect(find.byType(ListTile), findsNothing);
  });

  testWidgets('without the permission nothing is asked or said', (
    tester,
  ) async {
    await _pump(
      tester,
      FakeMcqRepository()..reviews = _waiting(2),
      reviewer: false,
    );

    expect(find.byType(ListTile), findsNothing);
  });
}
