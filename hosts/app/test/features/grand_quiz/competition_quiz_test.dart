import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/models/competition_quiz.dart';
import 'package:the_strong_rope/features/grand_quiz/models/quiz_info.dart';
import 'package:the_strong_rope/features/grand_quiz/providers/grand_quiz_provider.dart';
import 'package:the_strong_rope/features/grand_quiz/repositories/competition_quiz_repository.dart';
import 'package:the_strong_rope/features/grand_quiz/repositories/grand_quiz_repository.dart';
import 'package:the_strong_rope/features/grand_quiz/screens/competition_overview_screen.dart';
import 'package:the_strong_rope/features/grand_quiz/screens/competition_quiz_screen.dart';
import 'package:the_strong_rope/features/grand_quiz/screens/competition_rules_screen.dart';
import 'package:the_strong_rope/features/grand_quiz/screens/competition_winners_screen.dart';
import 'package:the_strong_rope/features/grand_quiz/widgets/grand_quiz_banner.dart';

Map<String, dynamic> _episode({
  String state = 'open',
  bool canWin = true,
  String? reason,
  Map<String, dynamic>? result,
  String? banner,
}) => {
  'competition_id': 3,
  'episode': 1,
  'title': 'Synthetic quiz',
  'banner_url': banner,
  'starts_at': '2027-01-02T21:00:00+05:30',
  'ends_at': '2027-01-02T22:30:00+05:30',
  'server_time': '2027-01-02T21:00:00+05:30',
  'state': state,
  'can_win': canWin,
  'reason': reason,
  'questions': state == 'open'
      ? [
          {
            'id': 11,
            'text': 'One?',
            'options': ['Yes', 'No'],
          },
          {
            'id': 12,
            'text': 'Two?',
            'options': ['Up', 'Down'],
          },
        ]
      : null,
  'result': result,
};

final _entered = _episode(
  state: 'entered',
  result: {
    'correct': 1,
    'questions': 2,
    'passed': false,
    'answers': [
      {
        'id': 11,
        'text': 'One?',
        'options': ['Yes', 'No'],
        'your_option': 2,
        'correct_option': 1,
      },
      {
        'id': 12,
        'text': 'Two?',
        'options': ['Up', 'Down'],
        'your_option': null,
        'correct_option': 2,
      },
    ],
  },
);

const _noWinners = <String, dynamic>{
  'title': 'Synthetic quiz',
  'series': '',
  'kind': 'mega',
  'banner_url': null,
  'mega_winner': null,
  'student_winner': null,
  'episodes': <Object?>[],
  'prizes': <Object?>[],
};

class _Quiz implements CompetitionQuizRepository {
  _Quiz(this.view);

  Map<String, dynamic> view;
  Object? failure;
  String? rulesBanner;
  Map<String, dynamic> published = _noWinners;
  int reads = 0;
  final sent = <Map<int, int>>[];

  Map<String, dynamic>? list;

  @override
  Future<QuizOverview> overview(int id) async => QuizOverview.fromJson(list);

  @override
  Future<QuizEpisodeView> episode(int id, int number) async {
    reads++;
    return QuizEpisodeView.fromJson(view);
  }

  @override
  Future<QuizEpisodeView> enter(
    int id,
    int number,
    Map<int, int> answers,
  ) async {
    sent.add(Map.of(answers));
    if (failure case final failed?) throw failed;
    return QuizEpisodeView.fromJson(view = _entered);
  }

  @override
  Future<QuizWinnersPage> winners(int id) async =>
      QuizWinnersPage.fromJson(published);

  @override
  Future<QuizRules> rules(int id) async => QuizRules.fromJson({
    'title': 'Rules of Synthetic quiz',
    'intro': 'This quiz is for learning.',
    'sections': [
      {
        'heading': 'Taking part',
        'lines': ['Sign in with your TSR account.'],
      },
    ],
    'added_text': 'Words of the team.',
    'banner_url': rulesBanner,
  });
}

Future<void> _show(WidgetTester tester, _Quiz quiz, Widget screen) async {
  tester.view.physicalSize = const Size(800, 3000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [competitionQuizRepositoryProvider.overrideWithValue(quiz)],
      child: MaterialApp(home: screen),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _tap(WidgetTester tester, String key) async {
  await tester.tap(find.byKey(Key(key)));
  await tester.pumpAndSettle();
}

/// What `GET /quiz/info` answers a member while our quiz is live.
final _home = {
  'type': 'grand',
  'name': 'Synthetic quiz',
  'status': 'live',
  'message': 'Quiz is now live! Click the link to participate.',
  'auth': {'method': 'firebase', 'can_register': true},
  'episodes': {
    'total': 1,
    'current_day': 1,
    'current_episode': 1,
    'list': [
      {
        'id': 1,
        'number': 1,
        'status': 'live',
        'form_id': '3',
        'participation': {
          'form_id': '3',
          'form_base_url': 'https://app.example.invalid/quiz/3/1',
        },
      },
    ],
  },
  'competition_id': 3,
  'rules_url': 'https://app.example.invalid/quiz/3/rules',
};

class _Home extends GrandQuizRepository {
  _Home([Map<String, dynamic>? answer]) : answer = answer ?? _home;

  final Map<String, dynamic> answer;

  @override
  Future<QuizInfoResponse> getQuizInfo({
    User? currentUser,
    bool forceRefresh = false,
  }) async => QuizInfoResponse(success: true, data: QuizInfo.fromJson(answer));
}

const _screen = CompetitionQuizScreen(id: 3, episode: 1);

void main() {
  // Every phone still open at the end of a live quiz: a read a second each
  // would be a thousand calls a second.
  testWidgets('after the end the episode is read once, then every 30 seconds', (
    tester,
  ) async {
    final quiz = _Quiz(
      _episode()..['server_time'] = '2027-01-02T22:29:58+05:30',
    );
    await _show(tester, quiz, _screen);
    await _tap(tester, 'quiz-start');
    quiz.view = _episode()..['server_time'] = '2027-01-02T22:30:00+05:30';
    quiz.reads = 0;

    for (var second = 0; second < 62; second++) {
      await tester.pump(const Duration(seconds: 1));
    }

    // At the end (2 s), then 30 and 60 seconds after it.
    expect(quiz.reads, 3);
  });

  testWidgets('a member starts, answers, sends and sees the result', (
    tester,
  ) async {
    final quiz = _Quiz(_episode());
    await _show(tester, quiz, _screen);

    expect(find.text('Synthetic quiz'), findsWidgets);
    expect(
      find.text('Closes on 2 January 2027 at 10:30 PM (India time).'),
      findsOneWidget,
    );
    expect(find.text('One?'), findsNothing);
    await _tap(tester, 'quiz-start');
    expect(find.text('Time left: 1 h 30 min'), findsOneWidget);
    await _tap(tester, 'quiz-option-11-2');
    await _tap(tester, 'quiz-send');
    expect(
      find.text('1 question has no answer. It counts as wrong.'),
      findsOneWidget,
    );
    await _tap(tester, 'quiz-send-confirm');

    expect(quiz.sent, [
      {11: 2},
    ]);
    expect(find.text('Your entry was received.'), findsOneWidget);
    expect(find.text('You scored 1 out of 2.'), findsOneWidget);
    expect(find.text('Your answer: No'), findsOneWidget);
    expect(find.text('Correct answer: Yes'), findsOneWidget);
    expect(find.text('Your answer: none'), findsOneWidget);
  });

  testWidgets('a failed send keeps the answers and offers to send again', (
    tester,
  ) async {
    final quiz = _Quiz(_episode())..failure = const ApiException('offline', 0);
    await _show(tester, quiz, _screen);
    await _tap(tester, 'quiz-start');
    await _tap(tester, 'quiz-option-11-1');
    await _tap(tester, 'quiz-option-12-2');
    await _tap(tester, 'quiz-send');

    expect(find.text('Send again'), findsOneWidget);
    quiz.failure = const ApiException('This quiz has closed.', 409);
    await _tap(tester, 'quiz-send');
    expect(find.text('This quiz has closed.'), findsOneWidget);
    quiz.failure = null;
    await _tap(tester, 'quiz-send');

    expect(quiz.sent, hasLength(3));
    expect(quiz.sent.last, {11: 1, 12: 2});
    expect(find.text('Your entry was received.'), findsOneWidget);
  });

  testWidgets('a refusal is dropped once the end is moved', (tester) async {
    final quiz = _Quiz(_episode())
      ..failure = const ApiException('This quiz has closed.', 409);
    await _show(tester, quiz, _screen);
    await _tap(tester, 'quiz-start');
    await _tap(tester, 'quiz-option-11-1');
    await _tap(tester, 'quiz-option-12-2');
    await _tap(tester, 'quiz-send');
    expect(find.byKey(const Key('quiz-message')), findsOneWidget);

    quiz.view = {..._episode(), 'ends_at': '2027-01-03T22:30:00+05:30'};
    await tester.pump(const Duration(seconds: 30));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('quiz-message')), findsNothing);
  });

  testWidgets('who cannot win is told why before starting', (tester) async {
    await _show(
      tester,
      _Quiz(_episode(canWin: false, reason: 'You won recently.')),
      _screen,
    );

    expect(find.text('You won recently.'), findsOneWidget);
    expect(find.byKey(const Key('quiz-start')), findsOneWidget);
  });

  for (final (state, sentence) in [
    ('excluded', 'You cannot enter from here.'),
    ('upcoming', 'This quiz has not opened yet.'),
    ('closed', 'This quiz has closed.'),
  ]) {
    testWidgets('a $state quiz offers no start', (tester) async {
      await _show(
        tester,
        _Quiz(
          _episode(state: state, reason: state == 'excluded' ? sentence : null),
        ),
        _screen,
      );

      expect(find.text(sentence), findsOneWidget);
      expect(find.byKey(const Key('quiz-start')), findsNothing);
    });
  }

  testWidgets('the rules page shows the sentences and the added text', (
    tester,
  ) async {
    await _show(tester, _Quiz(_episode()), const CompetitionRulesScreen(id: 3));

    expect(find.text('Rules of Synthetic quiz'), findsOneWidget);
    expect(find.text('Taking part'), findsOneWidget);
    expect(find.text('Sign in with your TSR account.'), findsOneWidget);
    expect(find.text('Words of the team.'), findsOneWidget);
  });

  testWidgets('entries closed while answering are told, the answers stay', (
    tester,
  ) async {
    final quiz = _Quiz(_episode());
    await _show(tester, quiz, _screen);
    await _tap(tester, 'quiz-start');
    await _tap(tester, 'quiz-option-11-2');

    quiz.view = _episode(state: 'closed');
    await tester.pump(const Duration(seconds: 30));
    await tester.pumpAndSettle();

    expect(find.text('This quiz has closed.'), findsOneWidget);
    expect(find.text('One?'), findsNothing);
    expect(find.text('1. One?'), findsOneWidget);
    expect(find.byKey(const Key('quiz-send')), findsOneWidget);

    quiz.view = _episode();
    await tester.pump(const Duration(seconds: 30));
    await tester.pumpAndSettle();

    expect(find.text('This quiz has closed.'), findsNothing);
    await _tap(tester, 'quiz-send');
    await _tap(tester, 'quiz-send-confirm');
    expect(quiz.sent, [
      {11: 2},
    ]);
  });

  testWidgets('an episode without questions says so', (tester) async {
    await _show(tester, _Quiz(_episode(state: 'not_ready')), _screen);

    expect(
      find.text('The questions of this episode are not ready yet.'),
      findsOneWidget,
    );
    expect(find.byKey(const Key('quiz-start')), findsNothing);
  });

  testWidgets('a Mega quiz lists its episodes and how many are still needed', (
    tester,
  ) async {
    final quiz = _Quiz(_episode())
      ..list = {
        'kind': 'mega',
        'title': 'Synthetic Mega',
        'ends_at': '2027-01-06T21:00:00+05:30',
        'passed': 1,
        'minimum': 2,
        'can_answer': 2,
        'reason': null,
        'banner_url': null,
        'episodes': [
          {
            'number': 1,
            'state': 'entered',
            'starts_at': '2027-01-02T21:00:00+05:30',
            'correct': 3,
            'questions': 3,
            'passed': true,
          },
          {'number': 2, 'state': 'not_ready'},
          {
            'number': 3,
            'state': 'upcoming',
            'starts_at': '2027-01-04T21:00:00+05:30',
          },
        ],
      };

    await _show(tester, quiz, const CompetitionOverviewScreen(id: 3));

    expect(
      find.text(
        'You have passed 1 of 3 episodes. 2 are needed for the overall prizes.',
      ),
      findsOneWidget,
    );
    expect(find.text('You scored 3 out of 3: passed'), findsOneWidget);
    expect(
      find.text('The questions of this episode are not ready yet.'),
      findsOneWidget,
    );
    expect(
      find.text('Opens on 4 January at 9:00 PM (India time)'),
      findsOneWidget,
    );
  });

  // TC-R15-02: an installed build fills {form_id} into the address the answer
  // names; for a Mega quiz that must be the episode's own page.
  test('an installed build opens each Mega episode at its own page', () {
    final info = QuizInfo.fromJson({
      ..._home,
      'type': 'mega',
      'episodes': {
        'total': 2,
        'current_day': 2,
        'current_episode': 2,
        'list': [
          for (final n in [1, 2])
            {
              'id': n,
              'number': n,
              'status': n == 1 ? 'ended' : 'live',
              'form_id': '$n',
              'participation': {
                'form_id': '$n',
                'form_base_url': 'https://app.example.invalid/quiz/3/$n',
              },
            },
        ],
      },
    });

    final opened = [
      for (final episode in info.episodes!.list)
        episode.participation!.formBaseUrl!.replaceAll(
          '{form_id}',
          episode.participation!.formId!,
        ),
    ];
    expect(opened, [
      'https://app.example.invalid/quiz/3/1',
      'https://app.example.invalid/quiz/3/2',
    ]);
    expect(
      info.currentOrNextEpisode!.participation!.formBaseUrl,
      'https://app.example.invalid/quiz/3/2',
    );
  });

  test('the quiz links are app links; the rules and winners are public', () {
    expect(AppRoutes.isAppLink('/quiz/3'), isTrue);
    expect(AppRoutes.isAppLink('/quiz/3/1'), isTrue);
    expect(AppRoutes.isAppLink('/quiz/3/rules'), isTrue);
    expect(AppRoutes.isAppLink('/quizzes/3'), isFalse);
    expect(AppRoutes.isPublicRoute('/quiz/3/rules'), isTrue);
    expect(AppRoutes.isPublicRoute('/quiz/3/winners'), isTrue);
    expect(AppRoutes.isPublicRoute('/quiz/3/1'), isFalse);
  });

  for (final path in ['/quiz/3/1', '/quiz/3/rules']) {
    // A link that sends a guest to sign-in comes back with nothing under it.
    testWidgets('$path opened as the only screen offers Home', (tester) async {
      final router = GoRouter(
        initialLocation: path,
        routes: [
          GoRoute(
            path: AppRoutes.home,
            builder: (context, state) => const Text('Home screen'),
          ),
          GoRoute(
            path: '/quiz/:id/rules',
            builder: (context, state) => const CompetitionRulesScreen(id: 3),
          ),
          GoRoute(
            path: '/quiz/:id/:episode',
            builder: (context, state) =>
                const CompetitionQuizScreen(id: 3, episode: 1),
          ),
        ],
      );
      addTearDown(router.dispose);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            competitionQuizRepositoryProvider.overrideWithValue(
              _Quiz(_episode()),
            ),
          ],
          child: MaterialApp.router(routerConfig: router),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byTooltip('Home'));
      await tester.pumpAndSettle();

      expect(find.text('Home screen'), findsOneWidget);
    });
  }

  testWidgets('the banner of our live quiz opens it in the app', (
    tester,
  ) async {
    final opened = <String>[];
    final router = GoRouter(
      routes: [
        GoRoute(
          path: '/',
          builder: (_, _) => const Scaffold(
            body: SingleChildScrollView(child: GrandQuizBanner()),
          ),
        ),
        GoRoute(
          path: '/quiz/:id/:episode',
          builder: (_, state) {
            opened.add(state.uri.path);
            return const Scaffold();
          },
        ),
      ],
    );
    addTearDown(router.dispose);
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          currentUserProvider.overrideWithValue(
            const User(
              id: 1,
              token: 900001,
              email: 'a@demo.invalid',
              name: 'Member',
              roleId: 0,
            ),
          ),
          grandQuizRepositoryProvider.overrideWithValue(_Home()),
        ],
        child: MediaQuery(
          data: const MediaQueryData(disableAnimations: true),
          child: MaterialApp.router(routerConfig: router),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await _tap(tester, 'quiz-banner-action');
    expect(opened, ['/quiz/3/1']);
  });

  // TC-R15-01: an installed build knows no competition_id. It opens the
  // address the answer's participation names, as it opens a Google form.
  testWidgets('the fields an installed build reads lead to the quiz', (
    tester,
  ) async {
    final opened = <String>[];
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          currentUserProvider.overrideWithValue(null),
          grandQuizRepositoryProvider.overrideWithValue(
            _Home(Map.of(_home)..remove('competition_id')),
          ),
        ],
        child: MediaQuery(
          data: const MediaQueryData(disableAnimations: true),
          child: MaterialApp(
            home: Scaffold(
              body: SingleChildScrollView(
                child: GrandQuizBanner(open: (url) async => opened.add(url)),
              ),
            ),
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await _tap(tester, 'quiz-banner-action');

    expect(opened, ['https://app.example.invalid/quiz/3/1']);
  });

  group('the winners page', () {
    const page = CompetitionWinnersScreen(id: 3);

    testWidgets('the overall winners stand above the episodes', (tester) async {
      final quiz = _Quiz(_episode())
        ..published = {
          ..._noWinners,
          'mega_winner': {'name': 'Member One', 'city': 'Mumbai, India'},
          'student_winner': {'name': 'Member Two', 'city': 'Pune, India'},
          'episodes': [
            for (final n in [2, 1])
              {
                'number': n,
                'winners': [
                  {'name': 'Daily $n', 'city': 'Surat, India'},
                ],
              },
          ],
        };

      await _show(tester, quiz, page);

      double top(String text) => tester.getTopLeft(find.text(text)).dy;
      final order = [
        'Mega winner',
        'Member One, Mumbai, India',
        'TSR student winner',
        'Member Two, Pune, India',
        'Episode 2',
        'Daily 2, Surat, India',
        'Episode 1',
        'Daily 1, Surat, India',
      ].map(top).toList();
      expect(order, [...order]..sort());
    });

    testWidgets('a Grand quiz lists its winners by prize', (tester) async {
      final quiz = _Quiz(_episode())
        ..published = {
          ..._noWinners,
          'kind': 'grand',
          'prizes': [
            {
              'label': 'First',
              'winners': [
                {'name': 'Member One', 'city': 'Mumbai, India'},
              ],
            },
          ],
        };

      await _show(tester, quiz, page);

      expect(find.text('First'), findsOneWidget);
      expect(find.text('Member One, Mumbai, India'), findsOneWidget);
      expect(find.text('Mega winner'), findsNothing);
    });

    testWidgets('before anything is published it says so', (tester) async {
      await _show(tester, _Quiz(_episode()), page);

      expect(
        find.text('The winners have not been announced yet.'),
        findsOneWidget,
      );
    });

    final link = find.byKey(const Key('quiz-winners'));

    for (final (name, view) in [
      ('the first screen', _episode()),
      ('the result', _entered),
    ]) {
      testWidgets('$name links to it once winners are published', (
        tester,
      ) async {
        await _show(tester, _Quiz(view), _screen);
        expect(link, findsNothing);

        await _show(tester, _Quiz(view), const Placeholder());
        await _show(
          tester,
          _Quiz({...view, 'winners_published': true}),
          _screen,
        );
        expect(link, findsOneWidget);
      });
    }

    testWidgets('the list of episodes links to it once winners are published', (
      tester,
    ) async {
      final list = <String, dynamic>{
        'kind': 'mega',
        'title': 'Synthetic Mega',
        'passed': 0,
        'minimum': 1,
        'can_answer': 0,
        'episodes': <Object?>[],
      };
      const screen = CompetitionOverviewScreen(id: 3);
      await _show(tester, _Quiz(_episode())..list = list, screen);
      expect(link, findsNothing);

      await _show(tester, _Quiz(_episode()), const Placeholder());
      await _show(
        tester,
        _Quiz(_episode())..list = {...list, 'winners_published': true},
        screen,
      );
      expect(link, findsOneWidget);
    });

    testWidgets('Home offers it while the answer names it', (tester) async {
      Future<void> home(Map<String, dynamic> answer) async {
        await tester.pumpWidget(
          ProviderScope(
            key: UniqueKey(),
            overrides: [
              currentUserProvider.overrideWithValue(null),
              grandQuizRepositoryProvider.overrideWithValue(_Home(answer)),
            ],
            child: const MediaQuery(
              data: MediaQueryData(disableAnimations: true),
              child: MaterialApp(
                home: Scaffold(
                  body: SingleChildScrollView(child: GrandQuizBanner()),
                ),
              ),
            ),
          ),
        );
        await tester.pumpAndSettle();
      }

      final button = find.byKey(const Key('quiz-banner-winners'));
      await home(_home);
      expect(button, findsNothing);
      await home({
        ..._home,
        'winners_url': 'https://app.example.invalid/quiz/3/winners',
      });
      expect(button, findsOneWidget);
    });
  });

  group('the banner', () {
    final banner = find.byKey(const Key('quiz-banner-picture'));
    String address() =>
        (find
                    .descendant(of: banner, matching: find.byType(Image))
                    .evaluate()
                    .single
                    .widget
                as Image)
            .image
            .toString();

    Map<String, dynamic> withBanner(Map<String, dynamic> episode) => {
      ...episode,
      'banner_url': '/competitions/3/banner/abc',
    };

    const screen = CompetitionQuizScreen(id: 3, episode: 1);

    testWidgets('it heads the first screen, the questions and the result', (
      tester,
    ) async {
      final quiz = _Quiz(withBanner(_episode()));
      await _show(tester, quiz, screen);
      final url = '${AppConstants.baseUrl}/competitions/3/banner/abc';
      expect(address(), contains(url));
      expect(find.text('Synthetic quiz'), findsOneWidget);

      await _tap(tester, 'quiz-start');
      expect(address(), contains(url));

      // The end is read again while answering: the banner stays.
      await tester.pump(const Duration(seconds: 31));
      await tester.pumpAndSettle();
      expect(address(), contains(url));

      quiz.view = withBanner(_entered);
      await _tap(tester, 'quiz-option-11-1');
      await _tap(tester, 'quiz-option-12-1');
      quiz.view = withBanner(_entered);
      await _tap(tester, 'quiz-send');
      expect(find.byKey(const Key('quiz-score')), findsOneWidget);
    });

    testWidgets('the result of an entry has it', (tester) async {
      await _show(tester, _Quiz(withBanner(_entered)), screen);

      expect(banner, findsOneWidget);
      expect(find.byKey(const Key('quiz-score')), findsOneWidget);
    });

    testWidgets('without one, or when it cannot be loaded, the title alone '
        'shows and the quiz goes on', (tester) async {
      await _show(tester, _Quiz(_episode()), screen);
      expect(banner, findsNothing);

      // A test has no network: the picture fails to load.
      await _show(tester, _Quiz(withBanner(_episode())), const Placeholder());
      await _show(tester, _Quiz(withBanner(_episode())), screen);
      expect(tester.getSize(banner).height, lessThanOrEqualTo(8));
      expect(find.text('Synthetic quiz'), findsOneWidget);
      expect(find.byKey(const Key('quiz-start')), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    testWidgets('it heads the rules', (tester) async {
      final quiz = _Quiz(_episode())
        ..rulesBanner = '/competitions/3/banner/abc';

      await _show(tester, quiz, const CompetitionRulesScreen(id: 3));

      expect(address(), contains('/competitions/3/banner/abc'));
    });
  });
}
