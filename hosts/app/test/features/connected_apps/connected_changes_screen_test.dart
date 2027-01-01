import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/models/connected_change.dart';
import 'package:the_strong_rope/features/connected_apps/providers/connected_apps_provider.dart';
import 'package:the_strong_rope/features/connected_apps/screens/connected_changes_screen.dart';

import 'fakes.dart';

/// TC-REP-R180 (app part): a super admin sees each change an AI app made.
void main() {
  late FakeRepository repository;

  setUp(() => repository = FakeRepository());

  ConnectedChange change(int id, {List<String>? lines}) => ConnectedChange(
    id: id,
    by: 'Member $id',
    app: 'ChatGPT',
    madeAt: DateTime(2027, 1, 2, 10, 5).toUtc(),
    lines: lines ?? ['Line $id'],
  );

  Future<void> pump(WidgetTester tester, {double width = 360}) async {
    await tester.binding.setSurfaceSize(Size(width, 2000));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStateProvider.overrideWith((ref) => FakeAuth()),
          connectedAppsRepositoryProvider.overrideWithValue(repository),
        ],
        child: const MaterialApp(home: ConnectedChangesScreen()),
      ),
    );
    await tester.pumpAndSettle();
  }

  for (final width in [360.0, 1600.0]) {
    testWidgets('TC-REP-R180 shows when, who, which app and the lines, in the '
        'order given, ${width.toInt()} wide', (tester) async {
      repository.changePages = [
        [
          change(
            2,
            lines: [
              'Add Member 900002 (900002) to a team with a rather long name '
                  'as member, and end the stand-in of Member 900003 (900003)',
              'No notice is sent',
            ],
          ),
          change(1),
        ],
      ];
      await pump(tester, width: width);

      expect(find.text('2 Jan 2027, 10:05'), findsNWidgets(2));
      expect(find.text('Member 2 with ChatGPT'), findsOneWidget);
      expect(find.textContaining('rather long name'), findsOneWidget);
      expect(find.text('No notice is sent'), findsOneWidget);
      expect(
        tester.getTopLeft(find.text('Member 2 with ChatGPT')).dy,
        lessThan(tester.getTopLeft(find.text('Member 1 with ChatGPT')).dy),
      );
      expect(find.text('Load more'), findsNothing);
      expect(tester.takeException(), isNull);
    });
  }

  testWidgets('TC-REP-R180 says so when no change was made', (tester) async {
    await pump(tester);

    expect(
      find.text('No changes have been made by an AI app yet.'),
      findsOneWidget,
    );
    expect(find.text('Load more'), findsNothing);
  });

  testWidgets('TC-REP-R180 loads the next page, and one shifted into it is '
      'shown once', (tester) async {
    repository.changePages = [
      [change(3), change(2)],
      [change(2), change(1)],
    ];
    await pump(tester);

    await tester.tap(find.text('Load more'));
    await tester.pumpAndSettle();

    expect(repository.asked, ['changes 1', 'changes 2']);
    expect(find.text('Line 2'), findsOneWidget);
    expect(find.text('Line 1'), findsOneWidget);
    expect(find.text('Load more'), findsNothing);
  });

  testWidgets('TC-REP-R180 a next page that fails is said and keeps the list', (
    tester,
  ) async {
    repository.changePages = [
      [change(2)],
      [change(1)],
    ];
    await pump(tester);
    repository.readError = const ApiException('down', 0);

    await tester.tap(find.text('Load more'));
    await tester.pumpAndSettle();

    expect(find.text('Could not load more changes'), findsOneWidget);
    expect(find.text('Line 2'), findsOneWidget);
    expect(find.text('Load more'), findsOneWidget);
  });

  testWidgets('TC-REP-R180 a load failure offers Retry', (tester) async {
    repository
      ..readError = const ApiException('down', 0)
      ..changePages = [
        [change(1)],
      ];
    await pump(tester);

    repository.readError = null;
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();

    expect(find.text('Line 1'), findsOneWidget);
  });
}
