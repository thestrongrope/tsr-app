import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_manage_list_screen.dart';

import '../reports/card_columns_expect.dart';

/// A server holding [count] quizzes, answering [size] to a page.
class _PagedRepository extends McqManageRepository {
  _PagedRepository({this.count = 45, this.size = 20});

  final int count;
  final int size;
  final calls = <(int, String?)>[];

  /// Set to hold back, or fail, the answer for one page.
  Completer<void>? holdPage2;
  bool failPage2 = false;

  @override
  Future<McqManageListResponse> getManageQuizzes(
    int classId, {
    int page = 1,
    int pageSize = 20,
    String? search,
  }) async {
    calls.add((page, search));
    if (page == 2 && failPage2) throw Exception('offline');
    if (page == 2 && search == null) await holdPage2?.future;
    final all = [
      for (var i = 1; i <= count; i++)
        McqManageQuiz(
          id: i,
          code: 'C$i',
          name: 'Quiz $i',
          topic: i.isEven ? 'Fiqh' : 'Seerah',
          classId: classId,
          createdAt: DateTime(2026, 10, 1),
        ),
    ];
    final found = [
      for (final quiz in all)
        if (search == null || quiz.topic == search) quiz,
    ];
    final items = found.skip((page - 1) * size).take(size).toList();
    return McqManageListResponse(
      total: found.length,
      page: page,
      pageSize: size,
      hasNext: (page - 1) * size + items.length < found.length,
      items: items,
    );
  }
}

Future<void> _open(
  WidgetTester tester,
  _PagedRepository repository, {
  bool wide = false,
}) async {
  if (wide) useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(wide),
        mcqManageRepositoryProvider.overrideWithValue(repository),
      ],
      child: const MaterialApp(home: McqManageListScreen(classId: 5)),
    ),
  );
  await tester.pumpAndSettle();
}

final _list = find.descendant(
  of: find.byType(ListView),
  matching: find.byType(Scrollable),
);

Future<void> _scrollToEnd(WidgetTester tester) async {
  for (var i = 0; i < 40; i++) {
    await tester.drag(_list.first, const Offset(0, -600));
    await tester.pump(const Duration(milliseconds: 100));
  }
}

Future<void> _search(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextField), text);
  await tester.pump(const Duration(milliseconds: 400));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('scrolling a phone list brings every page', (tester) async {
    final repository = _PagedRepository();
    await _open(tester, repository);

    await _scrollToEnd(tester);

    expect(find.text('Quiz 45'), findsOne);
    expect(repository.calls, [(1, null), (2, null), (3, null)]);
  });

  testWidgets('a first page that does not fill a wide window loads the rest', (
    tester,
  ) async {
    final repository = _PagedRepository(count: 12, size: 4);

    await _open(tester, repository, wide: true);

    expect(find.text('Quiz 12'), findsOne);
    expect(repository.calls, [(1, null), (2, null), (3, null)]);
  });

  testWidgets('search asks the server once, and its pages keep the search', (
    tester,
  ) async {
    final repository = _PagedRepository(count: 60);
    await _open(tester, repository);

    await tester.enterText(find.byType(TextField), 'Fi');
    await tester.pump(const Duration(milliseconds: 100));
    await _search(tester, 'Fiqh');

    expect(repository.calls, [(1, null), (1, 'Fiqh')]);
    expect(find.text('30 quizzes · create, publish & track scores'), findsOne);
    await _scrollToEnd(tester);
    expect(find.text('Quiz 60'), findsOne);
    expect(repository.calls.last, (2, 'Fiqh'));
  });

  testWidgets('a search that finds nothing says so', (tester) async {
    await _open(tester, _PagedRepository());

    await _search(tester, 'Tafsir');

    expect(find.text('No quiz matches your search.'), findsOne);
  });

  testWidgets('a late page of the old list is not added to a search', (
    tester,
  ) async {
    final repository = _PagedRepository(count: 8, size: 4)
      ..holdPage2 = Completer<void>();
    useDesktopWindow(tester);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [mcqManageRepositoryProvider.overrideWithValue(repository)],
        child: const MaterialApp(home: McqManageListScreen(classId: 5)),
      ),
    );
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 100));
    expect(repository.calls.last, (2, null));

    await tester.enterText(find.byType(TextField), 'Fiqh');
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump();
    repository.holdPage2!.complete();
    await tester.pumpAndSettle();

    expect(find.text('Quiz 8'), findsOne);
    expect(find.text('Quiz 5'), findsNothing);
  });

  testWidgets('a list reloaded while a page is on its way still gets it', (
    tester,
  ) async {
    final repository = _PagedRepository(count: 8, size: 4)
      ..holdPage2 = Completer<void>();
    useDesktopWindow(tester);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [mcqManageRepositoryProvider.overrideWithValue(repository)],
        child: const MaterialApp(home: McqManageListScreen(classId: 5)),
      ),
    );
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 100));
    expect(repository.calls.last, (2, null));

    final screen = tester.element(find.byType(McqManageListScreen));
    ProviderScope.containerOf(screen).invalidate(mcqManageListProvider(5));
    await tester.pump();
    await tester.pump();
    repository.holdPage2!.complete();
    await tester.pump(const Duration(seconds: 1));
    await tester.pump(const Duration(seconds: 1));

    expect(find.text('Quiz 8'), findsOne);
  });

  testWidgets('a page that fails is not asked again until Retry', (
    tester,
  ) async {
    final repository = _PagedRepository(count: 8, size: 4)..failPage2 = true;
    await _open(tester, repository);
    await _scrollToEnd(tester);
    await tester.pumpAndSettle();

    expect(repository.calls.where((c) => c.$1 == 2), hasLength(1));
    expect(find.text('Quiz 8'), findsNothing);

    repository.failPage2 = false;
    await tester.tap(find.text('Could not load more. Retry'));
    await tester.pumpAndSettle();
    await _scrollToEnd(tester);

    expect(find.text('Quiz 8'), findsOne);
  });
}
