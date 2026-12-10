import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/classes/models/class_manage.dart';
import 'package:the_strong_rope/features/classes/providers/class_manage_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/class_manage_repository.dart';
import 'package:the_strong_rope/features/classes/screens/class_schedule_screen.dart';
import 'package:the_strong_rope/features/classes/widgets/manage_schedule_tab.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

class _OneSlot extends ClassManageRepository {
  @override
  Future<ClassScheduleData> getSchedule(int classId) async => ClassScheduleData(
    schedules: const [
      ManageSchedule(
        id: 1,
        day: 6,
        hour: 20,
        minute: 30,
        timezone: 'Asia/Kolkata',
      ),
    ],
    timezones: const [
      ManageTimezone(timezone: 'Asia/Kolkata', label: 'Kolkata'),
    ],
  );
}

Future<void> _pump(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        classManageRepositoryProvider.overrideWithValue(_OneSlot()),
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      ],
      child: const MaterialApp(home: ClassScheduleScreen(classId: 4)),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the slots are a centred column on a wide window', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true);

    expectInCentredColumn(tester, find.byType(ManageSlotCard));
  });

  testWidgets('the slots are full width on a tablet', (tester) async {
    await _pump(tester, widePlatform: false);

    expectWiderThanColumn(tester, find.byType(ManageSlotCard));
  });
}
