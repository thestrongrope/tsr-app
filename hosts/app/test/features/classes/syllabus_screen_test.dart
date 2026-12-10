import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/providers.dart';
import 'package:the_strong_rope/features/classes/screens/syllabus_screen.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

class _OneItem extends SyllabusRepository {
  @override
  Future<SyllabusLevel> getSyllabusByLevel(
    int levelId, {
    bool forceRefresh = false,
  }) async => const SyllabusLevel(
    levelId: 3,
    levelName: 'Ammar',
    levelCode: 'AM',
    items: [
      SyllabusItem(
        id: 1,
        levelId: 3,
        subjectName: 'Fiqh',
        // A link, not a file: a file's download check reads the device.
        linkType: SyllabusLinkType.external,
        url: 'https://example.invalid/fiqh.pdf',
      ),
    ],
  );
}

Future<void> _pump(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        syllabusRepositoryProvider.overrideWithValue(_OneItem()),
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      ],
      child: const MaterialApp(home: SyllabusScreen(classId: 1, levelId: 3)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the items are a centred column on a wide window', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true);

    expectInCentredColumn(tester, find.byType(Card));
  });

  testWidgets('the items are full width on a tablet', (tester) async {
    await _pump(tester, widePlatform: false);

    expectWiderThanColumn(tester, find.byType(Card));
  });
}
