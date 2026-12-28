import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/features/admin/models/missing_details.dart';
import 'package:the_strong_rope/features/admin/providers/missing_details_provider.dart';
import 'package:the_strong_rope/features/admin/screens/classes_missing_details_screen.dart';

const _noStart = MissingDetailsClass(
  id: 11,
  code: 'MK1',
  name: 'Miqdad Gents',
  level: 'MIQDAD',
  teacher: 'Ali',
  missing: ['startDate'],
);

const _allThree = MissingDetailsClass(
  id: 12,
  code: 'AB2',
  name: 'Ammar Ladies',
  level: 'AMMAR',
  teacher: '',
  missing: ['startDate', 'language', 'city'],
);

Widget _wrap(
  Future<List<MissingDetailsClass>> Function() load, {
  List<String>? opened,
}) {
  final router = GoRouter(
    routes: [
      GoRoute(
        path: '/',
        builder: (_, _) => const ClassesMissingDetailsScreen(),
      ),
      GoRoute(
        path: '/classes/:classId/manage',
        builder: (_, state) {
          opened?.add(state.pathParameters['classId']!);
          return const Scaffold(body: Text('Manage screen'));
        },
      ),
    ],
  );
  return ProviderScope(
    key: UniqueKey(),
    overrides: [missingDetailsProvider.overrideWith((ref) => load())],
    child: MaterialApp.router(routerConfig: router),
  );
}

void main() {
  testWidgets('each class shows its code and what it lacks (GAPS-R2)', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap(() async => [_noStart, _allThree]));
    await tester.pumpAndSettle();

    expect(find.text('MK1'), findsOneWidget);
    expect(find.textContaining('Miqdad Gents'), findsNothing);
    expect(find.text('MIQDAD · Ali'), findsOneWidget);
    expect(find.text('No start date'), findsNWidgets(2));
    expect(find.text('No language'), findsOneWidget);
    expect(find.text('No city'), findsOneWidget);
    expect(find.text('2 with a missing detail'), findsOneWidget);
  });

  testWidgets('a row opens the class\'s manage screen (GAPS-R1)', (
    tester,
  ) async {
    final opened = <String>[];
    await tester.pumpWidget(_wrap(() async => [_noStart], opened: opened));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('missing-details-class-11')));
    await tester.pumpAndSettle();

    expect(opened, ['11']);
    expect(find.text('Manage screen'), findsOneWidget);
  });

  testWidgets('search finds a class by code or teacher (GAPS-R7)', (
    tester,
  ) async {
    await tester.pumpWidget(_wrap(() async => [_noStart, _allThree]));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'ab2');
    await tester.pumpAndSettle();
    expect(find.text('AB2'), findsOneWidget);
    expect(find.text('MK1'), findsNothing);
    expect(find.text('1 of 2 with a missing detail'), findsOneWidget);

    await tester.enterText(find.byType(TextField), 'ali');
    await tester.pumpAndSettle();
    expect(find.text('MK1'), findsOneWidget);
    expect(find.text('AB2'), findsNothing);
  });

  testWidgets('a search that finds nothing says so (GAPS-R7)', (tester) async {
    await tester.pumpWidget(_wrap(() async => [_noStart]));
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), 'Miqdad Gents');
    await tester.pumpAndSettle();

    expect(find.text('No class matches your search.'), findsOneWidget);
    expect(find.text('0 of 1 with a missing detail'), findsOneWidget);
    expect(
      find.text('Every class has its start date, language and city.'),
      findsNothing,
    );
  });

  testWidgets('with nothing missing it says so', (tester) async {
    await tester.pumpWidget(_wrap(() async => []));
    await tester.pumpAndSettle();

    expect(
      find.text('Every class has its start date, language and city.'),
      findsOneWidget,
    );
  });

  testWidgets('a failed load says so and offers a retry', (tester) async {
    var calls = 0;
    await tester.pumpWidget(
      _wrap(() async {
        calls++;
        if (calls == 1) throw Exception('offline');
        return [_noStart];
      }),
    );
    await tester.pumpAndSettle();
    expect(find.text('The classes could not be loaded.'), findsOneWidget);

    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();

    expect(find.text('MK1'), findsOneWidget);
  });

  test('a body that is not the answer throws; an unknown name is kept', () {
    expect(
      () => MissingDetailsClass.listFromJson({'items': []}),
      throwsFormatException,
    );
    expect(missingDetailLabel('teacher'), 'teacher');
    expect(missingDetailLabel('city'), 'City');
  });
}
