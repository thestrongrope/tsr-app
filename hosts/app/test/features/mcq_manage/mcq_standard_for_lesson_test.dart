import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_standard_screen.dart';

McqStandardTopic _topic(String name, String subject, int id, bool copied) =>
    McqStandardTopic(
      topic: name,
      formSubject: subject,
      subjects: [
        McqStandardSubject(
          subject: '$name book',
          quizzes: [
            McqStandardQuiz(
              id: id,
              code: 'S$id',
              topic: name,
              subject: '$name book',
              lesson: '$name lesson',
              name: 'One',
              copied: copied,
            ),
          ],
        ),
      ],
    );

class _Repository extends McqManageRepository {
  final copied = <int>{1};
  final requests = <int>[];
  Completer<int>? hold;
  ApiException? failure;

  @override
  Future<McqStandardResponse> getStandardQuizzes(int classId) async =>
      McqStandardResponse(
        classCode: 'MK5',
        topics: [
          _topic('Aqaed', 'aqaed', 1, copied.contains(1)),
          _topic('Quran', 'quran', 2, copied.contains(2)),
          _topic('Ahkam', 'ahkam', 3, copied.contains(3)),
        ],
      );

  @override
  Future<int> copyStandardQuiz(int classId, int mcqId) async {
    requests.add(mcqId);
    await hold?.future;
    if (failure != null) throw failure!;
    copied.add(mcqId);
    return 77;
  }
}

Future<_Repository> _open(WidgetTester tester, {Set<String>? taught}) async {
  tester.view.physicalSize = const Size(600, 1600);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final repository = _Repository();
  await tester.pumpWidget(
    ProviderScope(
      overrides: [mcqManageRepositoryProvider.overrideWithValue(repository)],
      child: MaterialApp.router(
        routerConfig: GoRouter(
          routes: [
            GoRoute(
              path: '/',
              builder: (_, _) => McqStandardScreen(classId: 5, taught: taught),
            ),
            GoRoute(
              path: '/classes/5/mcq/manage/77/edit',
              builder: (_, _) => const Scaffold(body: Text('editor')),
            ),
          ],
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
  return repository;
}

double _top(WidgetTester tester, String lesson) =>
    tester.getTopLeft(find.text('$lesson lesson - One')).dy;

void main() {
  testWidgets('TC-MCQFORM-R9-01 after a form: what was taught first, what the '
      'class has behind "Show all", and search finds the rest', (tester) async {
    await _open(tester, taught: {'ahkam', 'aqaed'});

    expect(find.text('Aqaed lesson - One'), findsNothing);
    expect(_top(tester, 'Ahkam'), lessThan(_top(tester, 'Quran')));

    await tester.tap(find.text('Show all'));
    await tester.pumpAndSettle();
    expect(_top(tester, 'Aqaed'), lessThan(_top(tester, 'Ahkam')));

    await tester.enterText(find.byType(TextField), 'quran');
    await tester.pumpAndSettle();
    expect(find.text('Quran lesson - One'), findsOneWidget);
    expect(find.text('Ahkam lesson - One'), findsNothing);
  });

  testWidgets('opened any other way the list is as before', (tester) async {
    await _open(tester);

    expect(find.text('Show all'), findsNothing);
    expect(_top(tester, 'Aqaed'), lessThan(_top(tester, 'Quran')));
    expect(_top(tester, 'Quran'), lessThan(_top(tester, 'Ahkam')));
  });

  testWidgets('TC-MCQFORM-R13-01, R10-01 two quick taps add it once and open '
      'its editor', (tester) async {
    final repository = await _open(tester, taught: {'ahkam'});
    repository.hold = Completer<int>();

    await tester.tap(find.text('Copy').first);
    await tester.tap(find.text('Copy').first);
    await tester.pump();
    repository.hold!.complete(0);
    await tester.pumpAndSettle();

    expect(repository.requests, [3]);
    expect(find.text('editor'), findsOneWidget);
  });

  testWidgets('TC-MCQFORM-R12-01 a refused one says why and the list stays', (
    tester,
  ) async {
    final repository = await _open(tester, taught: {'ahkam'});
    repository.failure = const ApiException('Not allowed today', 403);

    await tester.tap(find.text('Copy').first);
    await tester.pumpAndSettle();

    expect(find.textContaining('Not allowed today'), findsOneWidget);
    expect(find.text('Ahkam lesson - One'), findsOneWidget);
    repository.failure = null;
    await tester.pump(const Duration(seconds: 10));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Copy').first);
    await tester.pumpAndSettle();
    expect(find.text('editor'), findsOneWidget);
  });
}
