import 'dart:typed_data';

import 'package:file_selector_platform_interface/file_selector_platform_interface.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/admin/models/competition.dart';
import 'package:the_strong_rope/features/admin/models/competition_form.dart';
import 'package:the_strong_rope/features/admin/models/competition_run.dart';
import 'package:the_strong_rope/features/admin/models/india_time.dart';
import 'package:the_strong_rope/features/admin/providers/competition_provider.dart';
import 'package:the_strong_rope/features/admin/repositories/competition_repository.dart';
import 'package:the_strong_rope/features/admin/screens/competition_edit_screen.dart';
import 'package:the_strong_rope/features/admin/screens/competition_questions_screen.dart';
import 'package:the_strong_rope/features/admin/screens/competition_run_screen.dart';
import 'package:the_strong_rope/features/admin/screens/competition_themes_screen.dart';
import 'package:the_strong_rope/features/admin/screens/quiz_winners_reveal_screen.dart';
import 'package:the_strong_rope/features/admin/widgets/competition_list.dart';

Competition _quiz({
  String kind = grandKind,
  int version = 1,
  List<CompetitionEpisode>? episodes,
  List<String> missing = const ['Add at least one prize.'],
  String? endsAt,
  String state = 'testing',
  String? bannerUrl,
  String? winnersFrameUrl,
  String series = '',
  String rulesText = '',
  String title = 'Synthetic quiz',
}) => Competition(
  id: 7,
  kind: kind,
  title: title,
  series: series,
  rulesText: rulesText,
  winnersFrameUrl: winnersFrameUrl,
  passingPercent: 100,
  recentWinnerEpisodes: 2,
  state: state,
  version: version,
  endsAt: endsAt,
  bannerUrl: bannerUrl,
  missing: missing,
  episodes: episodes ?? const [CompetitionEpisode(id: 1, number: 1)],
);

/// The server as the screens see it: nothing reaches the network.
class _FakeRepository implements CompetitionRepository {
  Competition quiz = _quiz();
  CompetitionQuestions stored = const CompetitionQuestions(
    version: 1,
    questions: [],
  );
  Object? failSave;
  final calls = <String>[];
  Map<String, dynamic>? saved;
  List<CompetitionQuestion>? savedQuestions;
  bool? confirmed;

  @override
  Future<CompetitionPage> list(int page) async {
    calls.add('list $page');
    return CompetitionPage(
      items: [
        CompetitionSummary(
          id: 7,
          kind: grandKind,
          title: 'Synthetic quiz',
          endsAt: '2027-01-02T16:30:00+00:00',
        ),
      ],
      hasNext: page == 1,
    );
  }

  @override
  Future<Competition> create(String kind) async {
    calls.add('create $kind');
    return quiz = _quiz(kind: kind);
  }

  @override
  Future<Competition> get(int id) async => quiz;

  @override
  Future<Competition> save(int id, Map<String, dynamic> body) async {
    if (failSave != null) throw failSave!;
    saved = body;
    return quiz = _quiz(kind: quiz.kind, version: 2, missing: const []);
  }

  @override
  Future<Competition> copy(int id) async {
    calls.add('copy $id');
    return quiz;
  }

  @override
  Future<CompetitionQuestions> questions(int id, int episode) async => stored;

  @override
  Future<CompetitionQuestions> saveQuestions(
    int id,
    int episode, {
    required int version,
    required List<CompetitionQuestion> questions,
    bool confirmEntries = false,
  }) async {
    if (failSave != null) throw failSave!;
    savedQuestions = questions;
    confirmed = confirmEntries;
    return CompetitionQuestions(version: version + 1, questions: questions);
  }

  CompetitionRun running = _run();

  Object? failUpload;
  final uploaded = <Uint8List>[];

  @override
  Future<String?> uploadPicture(int id, String slot, Uint8List bytes) async {
    if (failUpload != null) throw failUpload!;
    uploaded.add(bytes);
    calls.add('upload $slot $id');
    return '/competitions/$id/pictures/$slot/key${uploaded.length}';
  }

  @override
  Future<String?> removePicture(int id, String slot) async {
    calls.add('remove $slot $id');
    return null;
  }

  var stock = <CompetitionTheme>[];

  @override
  Future<List<CompetitionTheme>> themes() async => stock;

  @override
  Future<CompetitionTheme> createTheme(String name, String rulesText) async {
    if (failSave != null) throw failSave!;
    calls.add('create theme $name');
    final theme = CompetitionTheme(
      id: 3,
      version: 1,
      name: name,
      rulesText: rulesText,
    );
    stock = [...stock, theme];
    return theme;
  }

  @override
  Future<CompetitionTheme> saveTheme(
    int id, {
    required int version,
    required String name,
    required String rulesText,
  }) async {
    calls.add('save theme $id $version $name');
    return CompetitionTheme(
      id: id,
      version: version + 1,
      name: name,
      rulesText: rulesText,
    );
  }

  @override
  Future<void> removeTheme(int id) async {
    calls.add('remove theme $id');
    stock = [
      for (final theme in stock)
        if (theme.id != id) theme,
    ];
  }

  @override
  Future<String?> uploadThemePicture(
    int id,
    String slot,
    Uint8List bytes,
  ) async {
    calls.add('upload theme $slot $id');
    return '/competition-themes/$id/pictures/$slot/key';
  }

  @override
  Future<String?> removeThemePicture(int id, String slot) async {
    calls.add('remove theme $slot $id');
    return null;
  }

  @override
  Future<Competition> pickTheme(
    int id, {
    required int version,
    required int? themeId,
    required bool replace,
  }) async {
    if (failSave != null) throw failSave!;
    calls.add('pick $version $themeId $replace');
    final theme = stock.where((t) => t.id == themeId).firstOrNull;
    return quiz = _quiz(
      version: version + 1,
      series: theme?.name ?? '',
      rulesText: theme?.rulesText ?? quiz.rulesText,
      bannerUrl: theme == null ? quiz.bannerUrl : '/competitions/7/b',
      winnersFrameUrl: theme == null
          ? quiz.winnersFrameUrl
          : '/competitions/7/f',
    );
  }

  @override
  Future<CompetitionRun> run(int id) async => running;

  @override
  Future<CompetitionRun> setState(int id, String state, int version) async {
    calls.add('state $state $version');
    return running = _run(state: state);
  }

  @override
  Future<CompetitionRun> clearTestEntries(int id) async {
    calls.add('clear');
    return running;
  }

  @override
  Future<CompetitionRun> publish(int id, int latestWinner) async {
    calls.add('publish $id $latestWinner');
    return running = _run(ended: true, winners: true);
  }

  @override
  Future<CompetitionRun> draw(
    int id, {
    required bool again,
    String? kind,
  }) async {
    calls.add(['draw', again, ?kind].join(' '));
    return kind == null && running.episodes.isEmpty
        ? running = _run(ended: true, winners: true, message: 'Drawn.')
        : running;
  }

  @override
  Future<CompetitionRun> setEntries(
    int id, {
    required bool open,
    required int version,
  }) async {
    calls.add('entries ${open ? 'open' : 'closed'} $version');
    return running = _run(closed: !open);
  }

  @override
  Future<CompetitionRun> leftOut(int id, int token, {required bool out}) async {
    calls.add('left out $token $out');
    return running;
  }

  var found = <CompetitionMember>[];

  @override
  Future<List<CompetitionMember>> searchMembers(String term) async {
    calls.add('search $term');
    return found;
  }

  @override
  Future<CompetitionRun> invite(
    int id,
    int token, {
    required bool invited,
  }) async {
    calls.add('invite $token $invited');
    return running = _run(
      invited: [
        if (invited) {'token': token, 'name': 'Member Three'},
      ],
    );
  }
}

CompetitionRun _run({
  String state = 'testing',
  bool ended = false,
  bool winners = false,
  String? message,
  bool closed = false,
  int unpublished = 0,
  List<Map<String, dynamic>> episodes = const [],
  bool overall = false,
  List<String> warnings = const [],
  List<Map<String, dynamic>> invited = const [],
}) => CompetitionRun.fromJson({
  'invited': invited,
  'entries_closed': closed,
  'unpublished': unpublished,
  'latest_winner': winners ? 31 : 0,
  'warnings': warnings,
  'episodes': episodes,
  'mega': null,
  'mega_student': null,
  'shortage': null,
  'again_episode': episodes.any((e) => (e['winners'] as List).isNotEmpty)
      ? 1
      : null,
  'overall_offered': overall,
  'state': state,
  'version': 4,
  'entries': 5,
  'passed': 3,
  'can_win': 2,
  'draw_offered': ended,
  'can_reset': state == 'testing',
  'no_longer_pass': 0,
  'message': message,
  'prizes': [
    {
      'prize': 1,
      'label': 'First',
      'count': 2,
      'winners': [
        if (winners)
          {
            'place': 1,
            'token': 900001,
            'name': 'Member One',
            'city': 'Mumbai, India',
            'passes': true,
          },
      ],
    },
  ],
  'left_out': [
    {'token': 900002, 'name': 'Member Two', 'reason': 'recent_winner'},
  ],
});

/// The file chooser of the platform: answers with [file], or nothing as after Cancel.
class _Chooser extends FileSelectorPlatform {
  XFile? file;
  List<XTypeGroup>? asked;

  @override
  Future<XFile?> openFile({
    List<XTypeGroup>? acceptedTypeGroups,
    String? initialDirectory,
    String? confirmButtonText,
  }) async {
    asked = acceptedTypeGroups;
    return file;
  }
}

_Chooser _chooser([Uint8List? bytes]) {
  final old = FileSelectorPlatform.instance;
  addTearDown(() => FileSelectorPlatform.instance = old);
  final chooser = _Chooser()
    ..file = bytes == null ? null : XFile.fromData(bytes);
  return FileSelectorPlatform.instance = chooser;
}

String _bannerAddress(WidgetTester tester) =>
    (tester
                .widget<Image>(
                  find.descendant(
                    of: _key('competition-banner-preview'),
                    matching: find.byType(Image),
                  ),
                )
                .image
            as NetworkImage)
        .url;

Future<void> _open(
  WidgetTester tester,
  _FakeRepository repo,
  Widget home, {
  Size size = const Size(900, 2400),
}) async {
  tester.view.physicalSize = size;
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [competitionRepositoryProvider.overrideWithValue(repo)],
      child: MaterialApp(home: home),
    ),
  );
  await tester.pumpAndSettle();
}

Finder _key(String key) => find.byKey(Key(key));

Future<void> _tap(WidgetTester tester, String key) async {
  await tester.ensureVisible(_key(key));
  await tester.tap(_key(key));
  await tester.pumpAndSettle();
}

Future<void> _type(WidgetTester tester, String key, String text) async {
  await tester.ensureVisible(_key(key));
  await tester.enterText(_key(key), text);
  await tester.pump();
}

void main() {
  test('times are typed and shown in India time', () {
    expect(indiaText('2027-01-02T16:30:00+00:00'), '2027-01-02 22:00');
    expect(indiaIso('2027-01-02 22:00'), '2027-01-02T22:00:00+05:30');
    expect(indiaIso('  '), isNull);
    expect(() => indiaIso('2027-13-02 22:00'), throwsFormatException);
    expect(() => indiaIso('tomorrow'), throwsFormatException);
  });

  testWidgets(
    'the list shows the quizzes, older ones and a new or copied one',
    (tester) async {
      final repo = _FakeRepository();
      await _open(
        tester,
        repo,
        const Scaffold(body: SingleChildScrollView(child: CompetitionList())),
      );

      expect(find.text('Quizzes on our own platform'), findsOneWidget);
      expect(
        find.textContaining('Ends 2027-01-02 22:00 India time'),
        findsOneWidget,
      );
      await _tap(tester, 'competition-more');
      expect(repo.calls, contains('list 2'));
      await _tap(tester, 'competition-new-mega');
      expect(repo.calls, contains('create mega'));
      expect(find.text('Mega quiz'), findsOneWidget);
      await tester.pageBack();
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Copy').first);
      await tester.pumpAndSettle();
      expect(repo.calls, contains('copy 7'));
    },
  );

  testWidgets('a save sends the whole quiz with times in India time', (
    tester,
  ) async {
    final repo = _FakeRepository();
    await _open(tester, repo, const CompetitionEditScreen(id: 7));
    expect(find.text('Add at least one prize.'), findsOneWidget);

    await _type(tester, 'competition-registration', '2027-01-01 09:00');
    await _type(tester, 'competition-start-0', '2027-01-02 21:00');
    await _type(tester, 'competition-ends', '2027-01-02 22:00');
    await _tap(tester, 'competition-add-prize');
    await _type(tester, 'competition-prize-label-0', 'First');
    await _type(tester, 'competition-prize-winners-0', '3');
    await _type(tester, 'competition-countries', 'Atlantis\nLemuria\n');
    await _tap(tester, 'competition-save');

    final body = repo.saved!;
    expect(body['version'], 1);
    expect(body['registration_at'], '2027-01-01T09:00:00+05:30');
    expect(body['ends_at'], '2027-01-02T22:00:00+05:30');
    expect(body['leaves_home_at'], isNull);
    expect(body['passing_percent'], 100);
    expect(body['minimum_episodes'], isNull);
    expect(body['prizes'], [
      {'label': 'First', 'winners': 3},
    ]);
    expect(body['excluded_countries'], ['Atlantis', 'Lemuria']);
    expect(body['episodes'], [
      {'id': 1, 'starts_at': '2027-01-02T21:00:00+05:30'},
    ]);
    expect(body['recent_winner_episodes'], 2);
    expect(body['rules_text'], '');
    expect(body.keys, isNot(contains('colors')));
    expect(body.keys, isNot(contains('banner_url')));
    // The series is the picked theme's name and the frame a picture: a save carries neither.
    expect(body.keys, isNot(contains('series')));
    expect(body.keys, isNot(contains('winners_frame_url')));
    expect(find.textContaining('Nothing is missing'), findsOneWidget);
  });

  testWidgets('a date that cannot be read is named and nothing is sent', (
    tester,
  ) async {
    final repo = _FakeRepository();
    await _open(tester, repo, const CompetitionEditScreen(id: 7));

    await _type(tester, 'competition-ends', 'tomorrow');
    await _tap(tester, 'competition-save');

    expect(repo.saved, isNull);
    expect(
      find.text('Quiz ends: type a date and time as 2027-01-05 19:00.'),
      findsOneWidget,
    );
  });

  test('what cannot be read is named as the screen names it', () {
    String refusal(String kind, void Function(CompetitionForm) type) {
      final form = CompetitionForm(_quiz(kind: kind));
      addTearDown(form.dispose);
      type(form);
      try {
        form.body();
      } on FormatException catch (e) {
        return e.message;
      }
      return '';
    }

    const time = 'type a date and time as 2027-01-05 19:00.';
    expect(
      refusal(grandKind, (f) => f.episodes.first.start.text = 'x'),
      'Quiz starts: $time',
    );
    expect(
      refusal(megaKind, (f) => f.episodes.first.start.text = 'x'),
      'Episode 1 starts: $time',
    );
    expect(
      refusal(megaKind, (f) => f.ends.text = 'x'),
      'Winner announcement episode starts: $time',
    );
    expect(
      refusal(grandKind, (f) => f.registration.text = 'x'),
      'Registration opens: $time',
    );
    expect(
      refusal(grandKind, (f) {
        f.addPrize();
        f.prizes.first.winners.text = 'two';
      }),
      'Prize 1: the number of winners must be a whole number.',
    );
    // Too big for the server to read, which would answer in technical words.
    expect(
      refusal(grandKind, (f) => f.passing.text = '3000000000'),
      'Passing score (percent): type a whole number.',
    );
    expect(
      refusal(megaKind, (f) => f.minimum.text = 'x'),
      'Episodes to pass for the overall prizes: type a whole number.',
    );
  });

  testWidgets('a refused save shows why and keeps what was typed', (
    tester,
  ) async {
    final repo = _FakeRepository()
      ..failSave = const ApiException('Someone else saved this quiz.', 409);
    await _open(tester, repo, const CompetitionEditScreen(id: 7));

    await _type(tester, 'competition-title', 'Mine');
    await _tap(tester, 'competition-save');

    expect(find.text('Someone else saved this quiz.'), findsOneWidget);
    expect(find.text('Mine'), findsOneWidget);
  });

  testWidgets('removing an episode with questions asks first and says so', (
    tester,
  ) async {
    final repo = _FakeRepository()
      ..quiz = _quiz(
        kind: megaKind,
        episodes: const [
          CompetitionEpisode(id: 1, number: 1),
          CompetitionEpisode(id: 2, number: 2, questionCount: 3),
        ],
      );
    await _open(tester, repo, const CompetitionEditScreen(id: 7));

    await _tap(tester, 'competition-remove-episode-1');
    expect(find.textContaining('has 3 questions'), findsOneWidget);
    await _tap(tester, 'competition-confirm');
    await _tap(tester, 'competition-add-episode');
    await _tap(tester, 'competition-save');

    expect(repo.saved!['remove_questions'], isTrue);
    expect(repo.saved!['episodes'], [
      {'id': 1, 'starts_at': null},
      {'id': null, 'starts_at': null},
    ]);
  });

  testWidgets('an episode with one question is asked about in the singular', (
    tester,
  ) async {
    final repo = _FakeRepository()
      ..quiz = _quiz(
        kind: megaKind,
        episodes: const [
          CompetitionEpisode(id: 1, number: 1),
          CompetitionEpisode(id: 2, number: 2, questionCount: 1),
        ],
      );
    await _open(tester, repo, const CompetitionEditScreen(id: 7));

    await _tap(tester, 'competition-remove-episode-1');

    expect(
      find.text(
        'Episode 2 has 1 question. It is removed with it when you save.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('questions are reached only with nothing unsaved', (
    tester,
  ) async {
    final repo = _FakeRepository();
    await _open(tester, repo, const CompetitionEditScreen(id: 7));
    bool enabled() =>
        tester
            .widget<OutlinedButton>(_key('competition-questions-0'))
            .onPressed !=
        null;
    expect(enabled(), isTrue);

    await _type(tester, 'competition-title', 'Changed');

    expect(enabled(), isFalse);
  });

  testWidgets('a question is saved with the option marked correct', (
    tester,
  ) async {
    final repo = _FakeRepository();
    await _open(
      tester,
      repo,
      const CompetitionQuestionsScreen(id: 7, episode: 1),
    );

    await _tap(tester, 'question-add');
    await _type(tester, 'question-0-text', 'Which one?');
    await _type(tester, 'question-0-option-0', 'This');
    await _type(tester, 'question-0-option-1', 'That');
    await _tap(tester, 'question-save');
    expect(repo.savedQuestions, isNull);
    expect(find.text('Question 1: mark the correct option.'), findsOneWidget);

    await _tap(tester, 'question-0-correct-1');
    await _tap(tester, 'question-0-add-option');
    await _type(tester, 'question-0-option-2', 'Other');
    await _tap(tester, 'question-0-remove-option-0');
    await _tap(tester, 'question-save');

    expect(repo.savedQuestions!.single.toJson(), {
      'text': 'Which one?',
      'options': ['That', 'Other'],
      'correct_option': 1,
    });
    expect(find.text('Saved.'), findsOneWidget);
  });

  Widget runScreen() =>
      CompetitionRunScreen(quiz: _quiz(missing: const []), framePath: null);

  testWidgets('make live asks first and says members get a notification', (
    tester,
  ) async {
    final repo = _FakeRepository();
    await _open(tester, repo, runScreen());
    expect(find.text('This quiz is in testing.'), findsOneWidget);
    expect(find.text('Entries: 5, passed: 3, can win: 2'), findsOneWidget);
    expect(
      find.text('Winners can be drawn once the quiz has ended.'),
      findsOneWidget,
    );

    await _tap(tester, 'run-make-live');
    expect(
      find.textContaining('all members get a notification'),
      findsOneWidget,
    );
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(repo.calls, isEmpty);

    await _tap(tester, 'run-make-live');
    await _tap(tester, 'run-confirm');
    expect(repo.calls, ['state live 4']);
    expect(find.text('This quiz is live.'), findsOneWidget);
    expect(_key('run-back'), findsOneWidget);
    expect(_key('run-clear'), findsNothing);
  });

  testWidgets('winners are published after asking, and then their page is '
      'offered', (tester) async {
    final repo = _FakeRepository()
      ..running = _run(ended: true, winners: true, unpublished: 1);
    await _open(tester, repo, runScreen());
    expect(_key('run-winners-page'), findsNothing);

    await _tap(tester, 'run-publish');
    expect(
      find.text('Publish 1 winner? Everyone can see their names and cities.'),
      findsOneWidget,
    );
    await _tap(tester, 'run-confirm');

    expect(repo.calls, ['publish 7 31']);
    expect(_key('run-publish'), findsNothing);
    expect(_key('run-winners-page'), findsOneWidget);
  });

  testWidgets('the draw, a second draw, the left out list and the winners', (
    tester,
  ) async {
    final repo = _FakeRepository()..running = _run(ended: true);
    await _open(tester, repo, runScreen());
    expect(find.text('Member Two (900002): won recently'), findsOneWidget);

    await _tap(tester, 'run-draw');
    expect(find.text('Member One, Mumbai, India (900001)'), findsOneWidget);
    expect(find.text('First: 1 of 2 drawn'), findsOneWidget);
    expect(find.text('Drawn.'), findsOneWidget);
    await _tap(tester, 'run-draw-again');
    await _tap(tester, 'run-confirm');
    await _tap(tester, 'run-allow-900002');
    await _type(tester, 'run-leave-number', '900003');
    await _tap(tester, 'run-leave-add');
    expect(repo.calls, [
      'draw false',
      'draw true',
      'left out 900002 false',
      'left out 900003 true',
    ]);

    await _tap(tester, 'run-show');
    expect(find.byType(QuizWinnersRevealScreen), findsOneWidget);
  });

  testWidgets(
    'a quiz in testing: a member is searched, invited and taken off',
    (tester) async {
      final repo = _FakeRepository()
        ..found = const [
          CompetitionMember(token: 900003, name: 'Member Three'),
        ];
      await _open(tester, repo, runScreen());
      expect(find.text('Invited to try it'), findsOneWidget);
      expect(
        find.text(
          'Each person invited gets one alert. Nobody else sees this quiz.',
        ),
        findsOneWidget,
      );

      await _type(tester, 'run-invite-search', 'z');
      await _tap(tester, 'run-invite-find');
      expect(
        find.text(
          'Type at least two letters of the name, or the whole number.',
        ),
        findsOneWidget,
      );
      await _type(tester, 'run-invite-search', 'three');
      await _tap(tester, 'run-invite-find');
      expect(find.text('Member Three (900003)'), findsOneWidget);
      await _tap(tester, 'run-invite-900003');
      expect(_key('run-uninvite-900003'), findsOneWidget);
      expect(_key('run-invite-900003'), findsNothing);

      // They have seen the answers of a quiz they tried.
      await _tap(tester, 'run-make-live');
      expect(find.textContaining('may have seen the answers'), findsOneWidget);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();

      await _tap(tester, 'run-uninvite-900003');
      expect(_key('run-uninvite-900003'), findsNothing);
      await _tap(tester, 'run-make-live');
      expect(find.textContaining('may have seen the answers'), findsNothing);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(repo.calls, [
        'search three',
        'invite 900003 true',
        'invite 900003 false',
      ]);
    },
  );

  testWidgets('a live quiz has no invitations', (tester) async {
    final repo = _FakeRepository()..running = _run(state: 'live');
    await _open(tester, repo, runScreen());

    expect(find.text('Invited to try it'), findsNothing);
    expect(_key('run-invite-search'), findsNothing);
  });

  testWidgets('closing asks with the number of entries, and opens again', (
    tester,
  ) async {
    final repo = _FakeRepository()..running = _run();
    await _open(tester, repo, runScreen());

    await _tap(tester, 'run-close');
    expect(
      find.text(
        '5 entries have been made. Nobody else can answer until you open '
        'entries again.',
      ),
      findsOneWidget,
    );
    await _tap(tester, 'run-confirm');
    expect(find.text('Entries are closed.'), findsOneWidget);
    await _tap(tester, 'run-open');
    await _tap(tester, 'run-confirm');

    expect(repo.calls, ['entries closed 4', 'entries open 4']);
    expect(find.text('Entries are closed.'), findsNothing);
  });

  testWidgets('a Mega quiz is drawn by episode and then overall, and a deleted '
      'account keeps its number', (tester) async {
    final repo = _FakeRepository()
      ..running = _run(
        overall: true,
        ended: true,
        warnings: ['Episode 2 has no questions.'],
        episodes: [
          {
            'number': 1,
            'starts_at': '2027-01-02T21:00:00+05:30',
            'questions': 3,
            'entries': 2,
            'passed': 1,
            'winners': [
              {
                'place': 1,
                'token': 900005,
                'name': '',
                'city': '',
                'passes': true,
              },
            ],
          },
        ],
      );
    await _open(
      tester,
      repo,
      CompetitionRunScreen(
        quiz: _quiz(kind: megaKind, endsAt: '2099-01-06T21:00:00+05:30'),
        framePath: null,
      ),
    );

    expect(find.text('Deleted account (900005)'), findsOneWidget);
    expect(find.text('Episode 2 has no questions.'), findsOneWidget);
    expect(
      find.text('Episode 1: 3 questions, 2 entries, 1 passed'),
      findsOneWidget,
    );
    await _tap(tester, 'run-draw');
    await _tap(tester, 'run-confirm');
    await _tap(tester, 'run-draw-again');
    await _tap(tester, 'run-confirm');
    await _tap(tester, 'run-draw-mega');
    expect(
      find.textContaining('until 6 January 2099 at 9:00 PM (India time),'),
      findsOneWidget,
    );
    await _tap(tester, 'run-confirm');
    await _tap(tester, 'run-draw-student');
    await _tap(tester, 'run-confirm');
    expect(repo.calls, [
      'draw false',
      'draw true',
      'draw false mega',
      'draw false mega_student',
    ]);

    await _tap(tester, 'run-show-episode-1');
    expect(find.text('Daily Prize Winner'), findsOneWidget);
    expect(find.text('Episode 1 winners'), findsOneWidget);
  });

  testWidgets('questions of a quiz with entries are saved only on a yes', (
    tester,
  ) async {
    final repo = _FakeRepository()
      ..stored = const CompetitionQuestions(
        version: 1,
        entries: 2,
        questions: [
          CompetitionQuestion(
            id: 11,
            text: 'One?',
            options: ['A', 'B'],
            correctOption: 1,
          ),
        ],
      );
    await _open(
      tester,
      repo,
      const CompetitionQuestionsScreen(id: 7, episode: 1),
    );

    await _tap(tester, 'question-0-correct-1');
    await _tap(tester, 'question-save');
    expect(find.textContaining('2 members have entered'), findsOneWidget);
    await _tap(tester, 'question-confirm');

    expect(repo.confirmed, isTrue);
    expect(repo.savedQuestions!.single.toJson()['id'], 11);
  });

  testWidgets('both screens stay usable on a phone', (tester) async {
    final repo = _FakeRepository()
      ..quiz = _quiz(kind: megaKind)
      ..stored = CompetitionQuestions(
        version: 1,
        questions: [
          CompetitionQuestion(
            text: 'Long ' * 40,
            options: ['A' * 300, 'B'],
            correctOption: 1,
          ),
        ],
      );
    const phone = Size(360, 700);

    await _open(tester, repo, const CompetitionEditScreen(id: 7), size: phone);
    // A Mega quiz has one field for its daily winners and can be run.
    expect(_key('competition-add-prize'), findsNothing);
    await _type(tester, 'competition-daily-winners', '3');
    expect(_key('competition-run'), findsOneWidget);
    expect(tester.takeException(), isNull);
    await tester.pumpWidget(const SizedBox());
    await _open(
      tester,
      repo,
      const CompetitionQuestionsScreen(id: 7, episode: 1),
      size: phone,
    );
    expect(tester.takeException(), isNull);
  });

  group('the banner', () {
    const editor = CompetitionEditScreen(id: 7);

    testWidgets('a chosen picture is sent and shown, and typing stays', (
      tester,
    ) async {
      final repo = _FakeRepository();
      final chooser = _chooser(Uint8List.fromList([1, 2, 3]));
      await _open(tester, repo, editor);
      expect(
        find.textContaining('Best shape 4:1 (1600 x 400). JPG or PNG'),
        findsOneWidget,
      );
      expect(_key('competition-banner-preview'), findsNothing);
      expect(_key('competition-banner-remove'), findsNothing);
      await _type(tester, 'competition-title', 'Not yet saved');

      await _tap(tester, 'competition-banner-choose');

      expect(repo.uploaded, [
        [1, 2, 3],
      ]);
      expect(
        _bannerAddress(tester),
        '${AppConstants.baseUrl}/competitions/7/pictures/banner/key1',
      );
      expect(find.text('Replace picture'), findsOneWidget);
      expect(find.text('Not yet saved'), findsOneWidget);
      expect(chooser.asked!.single.extensions, ['jpg', 'jpeg', 'png']);
    });

    testWidgets(
      'the quiz shows its banner when opened, and it can be removed',
      (tester) async {
        final repo = _FakeRepository()
          ..quiz = _quiz(bannerUrl: '/competitions/7/banner/old');
        await _open(tester, repo, editor);
        expect(
          _bannerAddress(tester),
          '${AppConstants.baseUrl}/competitions/7/banner/old',
        );

        await _tap(tester, 'competition-banner-remove');

        expect(repo.calls, ['remove banner 7']);
        expect(_key('competition-banner-preview'), findsNothing);
        // The banner's button and the winners frame's.
        expect(find.text('Choose picture'), findsNWidgets(2));
      },
    );

    testWidgets('a refusal is shown beside it and a cancel changes nothing', (
      tester,
    ) async {
      final repo = _FakeRepository()
        ..failUpload = const ApiException(
          'The banner must be a JPG or PNG picture.',
          422,
        );
      final chooser = _chooser(Uint8List.fromList([1]));
      await _open(tester, repo, editor);

      await _tap(tester, 'competition-banner-choose');

      expect(
        find.text('The banner must be a JPG or PNG picture.'),
        findsOneWidget,
      );
      expect(_key('competition-banner-preview'), findsNothing);
      chooser.file = null;
      repo.failUpload = null;
      await _tap(tester, 'competition-banner-choose');
      expect(repo.uploaded, isEmpty);
    });

    testWidgets('a file over 2 MB is named and not sent', (tester) async {
      final repo = _FakeRepository();
      _chooser(Uint8List(2 * 1024 * 1024 + 1));
      await _open(tester, repo, editor);

      await _tap(tester, 'competition-banner-choose');

      expect(find.text('The banner must be 2 MB or smaller.'), findsOneWidget);
      expect(repo.uploaded, isEmpty);
    });
  });

  group('themes', () {
    const editor = CompetitionEditScreen(id: 7);
    const theme = CompetitionTheme(
      id: 3,
      version: 4,
      name: 'Kull-e-Iman',
      rulesText: 'Theme rules.',
    );

    Future<void> choose(WidgetTester tester, String name) async {
      await _tap(tester, 'competition-theme');
      await tester.tap(find.text(name).last);
      await tester.pumpAndSettle();
    }

    String typed(WidgetTester tester, String key) => tester
        .widget<EditableText>(
          find.descendant(of: _key(key), matching: find.byType(EditableText)),
        )
        .controller
        .text;

    testWidgets(
      'a pick with something to lose asks first, and Cancel changes nothing',
      (tester) async {
        final repo = _FakeRepository()
          ..stock = [theme]
          ..quiz = _quiz(bannerUrl: '/competitions/7/pictures/banner/old');
        await _open(tester, repo, editor);
        expect(_key('competition-series'), findsNothing);
        expect(find.textContaining('(https)'), findsNothing);
        await _type(tester, 'competition-title', 'Not yet saved');

        await choose(tester, 'Kull-e-Iman');
        expect(
          find.text(
            "Replace this quiz's banner, winners frame and rules text "
            'with those of Kull-e-Iman?',
          ),
          findsOneWidget,
        );
        await tester.tap(find.text('Cancel'));
        await tester.pumpAndSettle();
        expect(repo.calls, isEmpty);
        expect(find.text('No theme'), findsOneWidget);

        await choose(tester, 'Kull-e-Iman');
        await _tap(tester, 'competition-confirm');

        expect(repo.calls, ['pick 1 3 true']);
        expect(find.text('Kull-e-Iman'), findsOneWidget);
        expect(typed(tester, 'competition-rules-text'), 'Theme rules.');
        expect(typed(tester, 'competition-title'), 'Not yet saved');
        expect(
          _bannerAddress(tester),
          '${AppConstants.baseUrl}/competitions/7/b',
        );
        expect(_key('competition-frame-preview'), findsOneWidget);

        await _tap(tester, 'competition-save');
        expect(repo.saved!['version'], 2);
        expect(repo.saved!['title'], 'Not yet saved');
      },
    );

    testWidgets('rules text typed and not saved counts as something to lose', (
      tester,
    ) async {
      final repo = _FakeRepository()..stock = [theme];
      await _open(tester, repo, editor);
      await _type(tester, 'competition-rules-text', 'Typed.');

      await choose(tester, 'Kull-e-Iman');

      expect(find.textContaining('with those of Kull-e-Iman?'), findsOneWidget);
    });

    testWidgets('an empty quiz is not asked, and No theme asks nothing', (
      tester,
    ) async {
      final repo = _FakeRepository()..stock = [theme];
      await _open(tester, repo, editor);

      await choose(tester, 'Kull-e-Iman');
      expect(repo.calls, ['pick 1 3 false']);
      await _type(tester, 'competition-rules-text', 'Typed.');
      await choose(tester, 'No theme');

      expect(repo.calls.last, 'pick 2 null false');
      expect(typed(tester, 'competition-rules-text'), 'Typed.');
    });

    testWidgets('a refused pick is shown', (tester) async {
      final repo = _FakeRepository()
        ..stock = [theme]
        ..failSave = const ApiException('Theme not found', 404);
      await _open(tester, repo, editor);

      await choose(tester, 'Kull-e-Iman');

      expect(find.text('Theme not found'), findsOneWidget);
    });

    testWidgets('the winners frame is chosen as the banner is', (tester) async {
      final repo = _FakeRepository();
      _chooser(Uint8List.fromList([1]));
      await _open(tester, repo, editor);

      await _tap(tester, 'competition-frame-choose');
      expect(repo.calls, ['upload frame 7']);
      expect(_key('competition-frame-preview'), findsOneWidget);
      await _tap(tester, 'competition-frame-remove');

      expect(repo.calls.last, 'remove frame 7');
      expect(_key('competition-frame-preview'), findsNothing);
    });

    testWidgets('a theme is added, given pictures, changed and removed', (
      tester,
    ) async {
      final repo = _FakeRepository();
      _chooser(Uint8List.fromList([1]));
      await _open(tester, repo, const CompetitionThemesScreen());

      await _tap(tester, 'theme-new');
      // Pictures belong to a saved theme.
      expect(_key('theme-banner-choose'), findsNothing);
      await _type(tester, 'theme-name', 'Panah-e-Kayenaat');
      await _type(tester, 'theme-rules', 'Its rules.');
      await _tap(tester, 'theme-save');
      await _tap(tester, 'theme-banner-choose');
      await _tap(tester, 'theme-frame-choose');
      await _type(tester, 'theme-name', 'Shahzadi-e-Kaunain');
      await _tap(tester, 'theme-save');

      expect(repo.calls, [
        'create theme Panah-e-Kayenaat',
        'upload theme banner 3',
        'upload theme frame 3',
        'save theme 3 1 Shahzadi-e-Kaunain',
      ]);

      await _tap(tester, 'theme-remove');
      expect(
        find.text('Quizzes that already use this theme stay as they are.'),
        findsOneWidget,
      );
      await _tap(tester, 'competition-confirm');

      expect(repo.calls.last, 'remove theme 3');
      expect(_key('theme-new'), findsOneWidget);
    });

    testWidgets('the list of quizzes leads to the themes', (tester) async {
      final repo = _FakeRepository()..stock = [theme];
      await _open(
        tester,
        repo,
        const Scaffold(body: SingleChildScrollView(child: CompetitionList())),
      );

      await _tap(tester, 'competition-themes');

      expect(find.text('Kull-e-Iman'), findsOneWidget);
    });

    testWidgets("the reveal is shown in the quiz's own frame", (tester) async {
      final repo = _FakeRepository()
        ..running = _run(state: 'live', ended: true, winners: true);
      await _open(
        tester,
        repo,
        CompetitionRunScreen(
          quiz: _quiz(missing: const []),
          framePath: '/competitions/7/pictures/frame/key',
        ),
      );

      await _tap(tester, 'run-show');
      await tester.pumpAndSettle();

      expect(
        tester
            .widget<QuizWinnersRevealScreen>(
              find.byType(QuizWinnersRevealScreen),
            )
            .frameUrl,
        '${AppConstants.baseUrl}/competitions/7/pictures/frame/key',
      );
    });
  });
}
