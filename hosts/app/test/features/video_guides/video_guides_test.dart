import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/user.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';
import 'package:the_strong_rope/features/profile/presentation/me_screen.dart';
import 'package:the_strong_rope/features/video_guides/models/video_guide.dart';
import 'package:the_strong_rope/features/video_guides/providers/video_guides_provider.dart';
import 'package:the_strong_rope/features/video_guides/screens/video_guides_screen.dart';

import '../../support/broken_links.dart';
import '../../support/video_guides.dart';

User _user({int id = 1, int token = 4321}) => User(
  id: id,
  token: token,
  email: 'a@example.invalid',
  name: 'Member',
  roleId: 0,
);

Widget _app(
  Widget home,
  FakeVideoGuides repository, {
  User? user,
  bool signedIn = true,
  List<Override> more = const [],
}) => ProviderScope(
  overrides: [
    videoGuidesRepositoryProvider.overrideWithValue(repository),
    currentUserProvider.overrideWithValue(signedIn ? user ?? _user() : null),
    ...more,
  ],
  child: MaterialApp(home: home),
);

Widget _me(FakeVideoGuides repository) => _app(
  const MeScreen(),
  repository,
  more: [unreadNotificationCountProvider.overrideWithValue(0)],
);

void main() {
  group('the list', () {
    test('is not asked for when signed out or for a guest', () async {
      for (final user in [null, _user(token: 0)]) {
        final repository = FakeVideoGuides([classFormsGuide]);
        final container = ProviderContainer(
          overrides: [
            videoGuidesRepositoryProvider.overrideWithValue(repository),
            currentUserProvider.overrideWithValue(user),
          ],
        );
        addTearDown(container.dispose);
        container.listen(videoGuidesProvider, (_, _) {});

        expect(await container.read(videoGuidesProvider.future), isEmpty);
        expect(repository.asked, 0);
      }
    });

    test('is asked for again when another member signs in', () async {
      final repository = FakeVideoGuides([classFormsGuide]);
      final who = StateProvider<User?>((ref) => _user());
      final container = ProviderContainer(
        overrides: [
          videoGuidesRepositoryProvider.overrideWithValue(repository),
          currentUserProvider.overrideWith((ref) => ref.watch(who)),
        ],
      );
      addTearDown(container.dispose);
      container.listen(videoGuidesProvider, (_, _) {});
      await container.read(videoGuidesProvider.future);

      container.read(who.notifier).state = _user(id: 2);
      await container.read(videoGuidesProvider.future);

      expect(repository.asked, 2);
    });

    test('reads the server answer and refuses another shape', () {
      final guides = VideoGuide.listFromJson([
        {
          'title': 'T',
          'description': 'D',
          'url': 'https://content.example.invalid/a.mp4',
        },
      ]);

      expect(guides.single.title, 'T');
      expect(guides.single.description, 'D');
      for (final body in <Object?>[
        null,
        {'guides': <Object>[]},
        [
          {'title': 'T', 'description': 'D'},
        ],
        [
          {'title': 'T', 'description': 'D', 'url': 'file:///etc/hosts'},
        ],
      ]) {
        expect(() => VideoGuide.listFromJson(body), throwsFormatException);
      }
    });
  });

  group('the page', () {
    testWidgets('lists each guide with its description', (tester) async {
      await tester.pumpWidget(
        _app(
          const VideoGuidesScreen(),
          FakeVideoGuides([classFormsGuide, mcqGuide]),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Video guides'), findsOneWidget);
      expect(find.text(classFormsGuide.title), findsOneWidget);
      expect(find.text(classFormsGuide.description), findsOneWidget);
      expect(find.text(mcqGuide.title), findsOneWidget);
    });

    testWidgets('asks once when it is the first to need the list', (
      tester,
    ) async {
      final repository = FakeVideoGuides([mcqGuide]);
      await tester.pumpWidget(_app(const VideoGuidesScreen(), repository));
      await tester.pumpAndSettle();

      expect(repository.asked, 1);
    });

    testWidgets('a tap opens the address outside the app', (tester) async {
      final opened = <Uri>[];
      await tester.pumpWidget(
        _app(
          VideoGuidesScreen(
            launch: (uri) async {
              opened.add(uri);
              return true;
            },
          ),
          FakeVideoGuides([mcqGuide]),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text(mcqGuide.title));
      await tester.pump();

      expect(opened, [Uri.parse(mcqGuide.url)]);
    });

    testWidgets('says so when the video cannot be opened', (tester) async {
      await tester.pumpWidget(
        _app(
          VideoGuidesScreen(launch: (_) async => false),
          FakeVideoGuides([mcqGuide]),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text(mcqGuide.title));
      await tester.pump();

      expect(find.text("Couldn't open the video."), findsOneWidget);
    });

    testWidgets('says so when the phone has no app for it', (tester) async {
      breakLinks(tester);
      await tester.pumpWidget(
        _app(const VideoGuidesScreen(), FakeVideoGuides([mcqGuide])),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text(mcqGuide.title));
      await tester.pump();

      expect(find.text("Couldn't open the video."), findsOneWidget);
    });

    testWidgets('a failure offers to try again', (tester) async {
      final repository = FakeVideoGuides([mcqGuide])..down = true;
      await tester.pumpWidget(_app(const VideoGuidesScreen(), repository));
      await tester.pumpAndSettle();

      expect(find.text(mcqGuide.title), findsNothing);
      repository.down = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();

      expect(find.text(mcqGuide.title), findsOneWidget);
    });

    testWidgets('says so when there is no guide for the person', (
      tester,
    ) async {
      await tester.pumpWidget(
        _app(const VideoGuidesScreen(), FakeVideoGuides()),
      );
      await tester.pumpAndSettle();

      expect(find.text('There are no video guides for you.'), findsOneWidget);
    });

    testWidgets('is asked for again when pulled to refresh', (tester) async {
      final repository = FakeVideoGuides([mcqGuide]);
      await tester.pumpWidget(_app(const VideoGuidesScreen(), repository));
      await tester.pumpAndSettle();

      repository.guides = const [];
      await tester.fling(find.text(mcqGuide.title), const Offset(0, 400), 1000);
      await tester.pumpAndSettle();

      expect(repository.asked, 2);
      expect(find.text(mcqGuide.title), findsNothing);
    });

    testWidgets('is asked for again when opened', (tester) async {
      final repository = FakeVideoGuides([mcqGuide]);
      await tester.pumpWidget(
        _app(
          Builder(
            builder: (context) => Scaffold(
              body: Consumer(
                builder: (context, ref, _) {
                  ref.watch(videoGuidesProvider);
                  return TextButton(
                    onPressed: () => Navigator.of(context).push(
                      MaterialPageRoute<void>(
                        builder: (_) => const VideoGuidesScreen(),
                      ),
                    ),
                    child: const Text('open'),
                  );
                },
              ),
            ),
          ),
          repository,
        ),
      );
      await tester.pumpAndSettle();
      expect(repository.asked, 1);

      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();

      expect(repository.asked, 2);
    });
  });

  group('Me', () {
    testWidgets('links to the page when there is a guide', (tester) async {
      await tester.pumpWidget(_me(FakeVideoGuides([mcqGuide])));
      await tester.pumpAndSettle();

      expect(find.text('Video guides'), findsOneWidget);
    });

    testWidgets('has no link when there is no guide', (tester) async {
      await tester.pumpWidget(_me(FakeVideoGuides()));
      await tester.pumpAndSettle();

      expect(find.text('Video guides'), findsNothing);
    });

    testWidgets('has no link and no error when the list fails', (tester) async {
      await tester.pumpWidget(_me(FakeVideoGuides([mcqGuide])..down = true));
      await tester.pumpAndSettle();

      expect(find.text('Video guides'), findsNothing);
      expect(find.textContaining('went wrong'), findsNothing);
      expect(find.text('Retry'), findsNothing);
    });
  });
}
