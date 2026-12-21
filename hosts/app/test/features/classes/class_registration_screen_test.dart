import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/features/classes/models/class_registration.dart';
import 'package:the_strong_rope/features/classes/providers/class_registration_provider.dart';
import 'package:the_strong_rope/features/classes/screens/class_registration_screen.dart';

import '../../core/layout/reading_width_expect.dart';
import '../reports/card_columns_expect.dart';

Future<void> _pump(
  WidgetTester tester, {
  required bool widePlatform,
  bool enrolled = false,
}) async {
  useDesktopWindow(tester);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        classRegistrationFormProvider.overrideWith(
          (ref) async => const ClassRegistrationFormData(),
        ),
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
        if (enrolled)
          capabilitiesProvider.overrideWithValue(
            Capabilities.of(
              payload: const PermissionsPayload(
                version: 5,
                permissions: [],
                scopes: PermissionScopes(enrolled: [1]),
                issuedAt: '',
                revision: '0123456789abcdef',
              ),
              classes: null,
            ),
          ),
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

  testWidgets('a member with no class sees a class request (SPROF-R1)', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true);
    await tester.scrollUntilVisible(
      find.text('Submit Registration'),
      300,
      scrollable: find.byType(Scrollable).first,
    );

    expect(find.text('Class Registration'), findsOneWidget);
    expect(find.text('Student profile'), findsNothing);
  });

  testWidgets('a member in a class sees the student profile, not a request', (
    tester,
  ) async {
    await _pump(tester, widePlatform: true, enrolled: true);

    expect(find.text('Student profile'), findsOneWidget);
    expect(find.textContaining('Request'), findsNothing);
    expect(find.textContaining('not enrolled'), findsNothing);
    await tester.scrollUntilVisible(
      find.text('Save changes'),
      300,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.text('Submit Registration'), findsNothing);
  });
}
