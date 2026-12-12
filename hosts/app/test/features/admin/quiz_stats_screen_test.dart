import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/layout/width_class.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/utils/api_datetime.dart';
import 'package:the_strong_rope/features/admin/models/quiz_stats.dart';
import 'package:the_strong_rope/features/admin/providers/quiz_stats_provider.dart';
import 'package:the_strong_rope/features/admin/repositories/quiz_stats_repository.dart';
import 'package:the_strong_rope/features/admin/screens/quiz_stats_screen.dart';

Map<String, dynamic> _body({int quizDay = 2}) => {
  'quiz_day': quizDay,
  'stats_as_of': '2026-12-02T12:00:00',
  'totals': {
    'participants': {
      'total': 4,
      'by_episode': {'1': 4, '2': 2},
    },
    'valid': {
      'total': 4,
      'by_episode': {'1': 3, '2': 1},
    },
    'winners': {
      'total': 4,
      'by_episode': {'1': 2, '2': 1},
    },
  },
  'city_count': 2,
  'cities': [
    {
      'rank': 1,
      'city': 'Mumbai, India',
      'total': 3,
      'by_episode': {'1': 3, '2': 1},
    },
    {
      'rank': 2,
      'city': 'Pune, India',
      'total': 1,
      'by_episode': {'1': 0, '2': 1},
    },
  ],
};

Map<String, dynamic> _member(int token, String name) => {
  'token': token,
  'name': name,
  'email': 'm$token@demo.invalid',
  'mobile': '+910000$token',
  'language': 'English',
  'gender': 'Male',
  'age_range': '26 to 40',
  'zip': '400001',
  'city': 'Mumbai',
  'country': 'India',
  'class': null,
};

class _FakeRepository implements QuizStatsRepository {
  _FakeRepository({Map<String, dynamic>? body}) : body = body ?? _body();

  Map<String, dynamic> body;
  Object? fail;
  final statsCalls = <String>[];
  final memberCalls = <String>[];
  List<Map<String, dynamic>> rows = [
    _member(900001, 'Alpha Member'),
    _member(900002, 'Bravo Member'),
    _member(900003, 'Charlie Member'),
  ];
  static const pageSize = 2;

  @override
  Future<QuizStats> stats({
    bool onlyWinners = false,
    bool onlyStudents = false,
  }) async {
    statsCalls.add('w=$onlyWinners s=$onlyStudents');
    if (fail != null) throw fail!;
    return QuizStats.fromJson(body);
  }

  @override
  Future<QuizStatsMembersPage> members({
    required String city,
    bool onlyWinners = false,
    bool onlyStudents = false,
    int page = 1,
  }) async {
    memberCalls.add('$city w=$onlyWinners s=$onlyStudents p=$page');
    if (fail != null) throw fail!;
    final from = (page - 1) * pageSize;
    final slice = rows.skip(from).take(pageSize).toList();
    return QuizStatsMembersPage.fromJson({
      'total': rows.length,
      'page': page,
      'pageSize': pageSize,
      'hasNext': from + slice.length < rows.length,
      'items': city == 'winners'
          ? [
              for (final m in slice) {'episode': '1', 'prize': '2', ...m},
            ]
          : slice,
    });
  }
}

Future<_FakeRepository> _open(
  WidgetTester tester, {
  void Function(_FakeRepository)? configure,
  bool widePlatform = false,
}) async {
  final repo = _FakeRepository();
  configure?.call(repo);
  await tester.pumpWidget(
    ProviderScope(
      key: UniqueKey(),
      overrides: [
        quizStatsRepositoryProvider.overrideWithValue(repo),
        wideLayoutPlatformProvider.overrideWithValue(widePlatform),
      ],
      child: const MaterialApp(home: QuizStatsScreen()),
    ),
  );
  await tester.pumpAndSettle();
  return repo;
}

void main() {
  // LAYOUT-R6
  testWidgets('a wide window stretches the table across the page', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(1920, 1080);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await _open(tester, widePlatform: true);

    expect(tester.getSize(find.byType(DataTable)).width, greaterThan(1800));
  });

  testWidgets('a tablet leaves the table at its own width', (tester) async {
    tester.view.physicalSize = const Size(1920, 1080);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await _open(tester);

    expect(tester.getSize(find.byType(DataTable)).width, lessThan(1800));
  });

  testWidgets('shows stats as of, the totals and the city table', (
    tester,
  ) async {
    await _open(tester);

    expect(
      find.text('Stats as of ${formatApiLocalDateTime('2026-12-02T12:00:00')}'),
      findsOneWidget,
    );
    expect(find.text('Ep 1'), findsOneWidget);
    expect(find.text('Ep 2'), findsOneWidget);
    expect(find.text('Participants'), findsOneWidget);
    expect(find.text('Total'), findsWidgets);
    expect(find.text('Winners'), findsOneWidget);
    expect(find.text('01. Mumbai, India'), findsOneWidget);
    expect(find.text('02. Pune, India'), findsOneWidget);
  });

  testWidgets('one episode shows no episode columns, as the page does', (
    tester,
  ) async {
    await _open(tester, configure: (r) => r.body = _body(quizDay: 1));

    expect(find.text('Ep 1'), findsNothing);
  });

  testWidgets('says so when nothing was downloaded', (tester) async {
    await _open(
      tester,
      configure: (r) => r.body = {..._body(), 'stats_as_of': null},
    );

    expect(find.text('Not downloaded yet.'), findsOneWidget);
  });

  testWidgets('the filters send only_winners and only_students', (
    tester,
  ) async {
    final repo = await _open(tester);
    expect(repo.statsCalls, ['w=false s=false']);

    await tester.tap(find.text('Only winners'));
    await tester.pumpAndSettle();
    expect(repo.statsCalls.last, 'w=true s=false');

    await tester.tap(find.text('Only students'));
    await tester.pumpAndSettle();
    expect(repo.statsCalls.last, 'w=true s=true');
  });

  testWidgets('tapping a city opens its members with the city and filters', (
    tester,
  ) async {
    final repo = await _open(tester);
    await tester.tap(find.text('Only students'));
    await tester.pumpAndSettle();

    await tester.tap(find.text('01. Mumbai, India'));
    await tester.pumpAndSettle();

    expect(repo.memberCalls.first, 'Mumbai, India w=false s=true p=1');
    expect(find.text('Alpha Member'), findsOneWidget);
    expect(find.text('m900001@demo.invalid'), findsOneWidget);
  });

  testWidgets('Winners opens the winners with episode and prize', (
    tester,
  ) async {
    final repo = await _open(tester);

    await tester.tap(find.text('Winners'));
    await tester.pumpAndSettle();

    expect(repo.memberCalls.first, startsWith('winners '));
    expect(find.text('Episode 1 | Prize 2'), findsWidgets);
  });

  testWidgets('a member list loads the next page while there is room', (
    tester,
  ) async {
    final repo = await _open(tester);
    await tester.tap(find.text('01. Mumbai, India'));
    await tester.pumpAndSettle();

    expect(repo.memberCalls.where((c) => c.endsWith('p=2')), hasLength(1));
    expect(find.text('Charlie Member'), findsOneWidget);
    expect(
      repo.memberCalls.where((c) => c.endsWith('p=3')),
      isEmpty,
      reason: 'hasNext was false after page 2',
    );
  });

  testWidgets('a 403 shows the refusal with Retry', (tester) async {
    await _open(
      tester,
      configure: (r) => r.fail = const ApiException(
        'You do not have permission to do that',
        403,
      ),
    );

    expect(find.text('You do not have permission to do that'), findsOneWidget);
    expect(find.text('Retry'), findsOneWidget);
  });
}
