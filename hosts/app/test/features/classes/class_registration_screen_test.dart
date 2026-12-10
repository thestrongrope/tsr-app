import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/features/classes/models/class_registration.dart';
import 'package:the_strong_rope/features/classes/providers/class_registration_provider.dart';
import 'package:the_strong_rope/features/classes/screens/class_registration_screen.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

Future<void> _pump(WidgetTester tester, {required bool widePlatform}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        classRegistrationFormProvider.overrideWith(
          (ref) async => const ClassRegistrationFormData(),
        ),
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      ],
      child: const MaterialApp(home: ClassRegistrationScreen()),
    ),
  );
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('the form is a centred column on a wide window', (tester) async {
    await _pump(tester, widePlatform: true);

    expectInCentredColumn(tester, find.byType(TextFormField));
  });

  testWidgets('the form is full width on a tablet', (tester) async {
    await _pump(tester, widePlatform: false);

    expectWiderThanColumn(tester, find.byType(TextFormField));
  });
}
