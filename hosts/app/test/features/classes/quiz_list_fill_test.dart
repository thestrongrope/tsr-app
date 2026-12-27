import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/classes/models/quiz.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/screens/quiz_list_screen.dart';

/// Two pages of quizzes; the second fails while [failing].
class _PagedRepository extends ClassesRepository {
  _PagedRepository({this.failing = false});

  bool failing;
  final pages = <int>[];

  @override
  Future<QuizListResponse> getClassQuizzes(
    int classId, {
    int page = 1,
    int pageSize = 20,
  }) async {
    pages.add(page);
    if (failing && page == 2) throw Exception('offline');
    final first = page == 1 ? 1 : 21;
    final last = page == 1 ? 20 : 25;
    return QuizListResponse(
      total: 25,
      page: page,
      pageSize: pageSize,
      hasNext: page == 1,
      items: [
        for (var i = first; i <= last; i++)
          Quiz(id: i, code: 'Q$i', name: 'Quiz $i', classId: classId),
      ],
    );
  }
}

/// A window so tall that the first page does not fill it.
Future<void> _open(WidgetTester tester, _PagedRepository repository) async {
  tester.view.physicalSize = const Size(900, 8000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [classesRepositoryProvider.overrideWithValue(repository)],
      child: const MaterialApp(home: QuizListScreen(classId: 5)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('a first page that does not fill the window loads the next', (
    tester,
  ) async {
    final repository = _PagedRepository();
    await _open(tester, repository);

    expect(repository.pages, [1, 2]);
    expect(find.text('Quiz 25'), findsOneWidget);
  });

  testWidgets('a failed next page is asked once, and Retry loads it', (
    tester,
  ) async {
    final repository = _PagedRepository(failing: true);
    await _open(tester, repository);

    expect(repository.pages, [1, 2], reason: 'no loop after the failure');
    expect(find.text('Could not load more quizzes.'), findsOneWidget);

    repository.failing = false;
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();

    expect(repository.pages, [1, 2, 2]);
    expect(find.text('Quiz 25'), findsOneWidget);
    expect(find.text('Could not load more quizzes.'), findsNothing);
  });
}
