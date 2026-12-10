import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/providers/mcq_manage_provider.dart';
import 'package:the_strong_rope/features/mcq_manage/repositories/mcq_manage_repository.dart';
import 'package:the_strong_rope/features/mcq_manage/screens/mcq_manage_list_screen.dart';

import '../reports/card_columns_expect.dart';

class _FakeRepository extends McqManageRepository {
  @override
  Future<McqManageListResponse> getManageQuizzes(
    int classId, {
    int page = 1,
    int pageSize = 20,
  }) async => McqManageListResponse(
    total: 2,
    page: 1,
    pageSize: 20,
    hasNext: false,
    items: [
      McqManageQuiz(
        id: 1,
        code: 'Q1',
        name: 'Alpha quiz',
        classId: classId,
        createdAt: DateTime(2026, 10, 1),
      ),
      McqManageQuiz(
        id: 2,
        code: 'Q2',
        name: 'Bravo quiz',
        classId: classId,
        createdAt: DateTime(2026, 10, 2),
        publishedAt: DateTime(2026, 10, 3),
        link: 'https://example.invalid/mcq/Q2',
      ),
    ],
  );
}

Future<void> _open(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
        mcqManageRepositoryProvider.overrideWithValue(_FakeRepository()),
      ],
      child: const MaterialApp(home: McqManageListScreen(classId: 5)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  // LAYOUT-R10
  testWidgets('a wide window shows the quiz cards side by side', (
    tester,
  ) async {
    await _open(tester, widePlatform: true);

    expect(find.text('2 quizzes · create, publish & track scores'), findsOne);
    expectSideBySide(tester, find.text('Alpha quiz'), find.text('Bravo quiz'));
  });

  testWidgets('a tablet keeps one column', (tester) async {
    await _open(tester, widePlatform: false);

    expectStacked(tester, find.text('Alpha quiz'), find.text('Bravo quiz'));
  });
}
