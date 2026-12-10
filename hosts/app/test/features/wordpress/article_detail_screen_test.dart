import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/wordpress/models/article.dart';
import 'package:the_strong_rope/features/wordpress/providers/providers.dart';
import 'package:the_strong_rope/features/wordpress/screens/article_detail_screen.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

final _article = Article(
  id: 7,
  date: DateTime(2026, 1, 2),
  title: 'On Patience',
  content: '<p>Be patient.</p>',
  excerpt: '',
  link: 'https://example.invalid/on-patience',
  author: 1,
  featuredMedia: 0,
  categories: const [],
  tags: const [],
);

Future<void> _pump(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        articleDetailProvider(7).overrideWith((ref) async => _article),
        isBookmarkedProvider(7).overrideWith((ref) => false),
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      ],
      child: const MaterialApp(home: ArticleDetailScreen(articleId: 7)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the article is a centred column on a wide window', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true);

    expectInCentredColumn(tester, find.byType(CustomScrollView));
  });

  testWidgets('the article is full width on a tablet', (tester) async {
    await _pump(tester, widePlatform: false);

    expectWiderThanColumn(tester, find.byType(CustomScrollView));
  });
}
