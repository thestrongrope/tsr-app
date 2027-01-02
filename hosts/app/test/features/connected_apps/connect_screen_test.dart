import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:riverpod/legacy.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/providers/connected_apps_provider.dart';
import 'package:the_strong_rope/features/connected_apps/screens/connect_screen.dart';

import 'fakes.dart';

/// TC-REP-R83-01 (app part): the Allow page names the app and where results
/// go, and nothing is allowed without a press.
void main() {
  late FakeAuth auth;
  late FakeRepository repository;
  late List<Uri> opened;
  var opens = true;
  PlatformException? openError;

  /// The permissions the app holds; none loaded unless a test says so.
  var permissions = const PermissionsState();

  setUp(() {
    auth = FakeAuth();
    repository = FakeRepository();
    opened = [];
    opens = true;
    openError = null;
    permissions = const PermissionsState();
  });

  Future<void> pump(WidgetTester tester, {String? request = 'req1'}) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStateProvider.overrideWith((ref) => auth),
          permissionsProvider.overrideWith((ref) => _Permissions(permissions)),
          connectedAppsRepositoryProvider.overrideWithValue(repository),
          openRedirectProvider.overrideWithValue((uri) async {
            opened.add(uri);
            if (openError != null) throw openError!;
            return opens;
          }),
        ],
        child: MaterialApp(home: ConnectScreen(requestId: request)),
      ),
    );
    await tester.pumpAndSettle();
  }

  Finder button(String label) => find.ancestor(
    of: find.text(label),
    matching: find.byWidgetPredicate((w) => w is ButtonStyleButton),
  );

  const binding =
      'Claude Code wants to connect to TSR as you. It can read the reports '
      'you may open, and look up people and classes you may see: names, contact '
      'details, attendance, MCQ results, recitation and who came to team '
      'meetings, children too. It can '
      'also read your own history of reports, with what you searched for. What it '
      'reads goes to the company behind that app. It can also save queries for you, which only you '
      'see; TSR keeps what was asked, not the answers. It cannot send '
      'messages.';
  const warning =
      'Only allow this if you were just adding TSR to that app yourself. Never '
      'send anyone the address of the page that opens next.';

  const changesWords =
      'It can also make changes as you, after showing you each one: teams, '
      'classes and students. It cannot change roles or permissions, delete '
      'members or send messages.';

  const feedbackLabel =
      'Also let it read the feedback members sent, answer it, and record a '
      "member's request. That member gets a message each time.";
  const withoutIt = 'Without this it cannot send messages.';

  Finder words(String text) => find.text(text, findRichText: true);

  /// A narrow phone, tall enough that the buttons under the longer words are
  /// built.
  Future<void> onAPhone(WidgetTester tester) async {
    await tester.binding.setSurfaceSize(const Size(360, 1800));
    addTearDown(() => tester.binding.setSurfaceSize(null));
  }

  testWidgets('TC-REP-R181-02 says that it can make changes, and Allow '
      'consents to them', (tester) async {
    repository.offersChanges = true;
    await onAPhone(tester);
    await pump(tester);

    expect(find.text(binding, findRichText: true), findsOneWidget);
    expect(find.text(changesWords), findsOneWidget);
    expect(repository.posted, isEmpty);

    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['allow req1 with changes']);
  });

  testWidgets('TC-REP-R181-02 where changes are not offered the page says '
      'nothing of them and Allow consents to none', (tester) async {
    await pump(tester);

    expect(find.text(changesWords), findsNothing);
    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['allow req1']);
  });

  testWidgets('TC-REP-R181-02 Cancel refuses, changes offered or not', (
    tester,
  ) async {
    repository.offersChanges = true;
    await onAPhone(tester);
    await pump(tester);

    await tester.tap(button('Cancel'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['refuse req1']);
  });

  testWidgets('TC-REP-R203-02 offers feedback unticked, and Allow alone '
      'consents to none of it', (tester) async {
    repository
      ..offersChanges = true
      ..offersFeedback = true;
    await onAPhone(tester);
    await pump(tester);

    expect(
      words(binding.replaceFirst(' It cannot send messages.', '')),
      findsOneWidget,
    );
    expect(
      find.text(
        changesWords.replaceFirst(
          ', delete members or send messages.',
          ', or delete members.',
        ),
      ),
      findsOneWidget,
    );
    expect(find.text(withoutIt), findsOneWidget);
    final box = tester.widget<CheckboxListTile>(
      find.widgetWithText(CheckboxListTile, feedbackLabel),
    );
    expect(box.value, isFalse);

    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['allow req1 with changes']);
  });

  for (final offersChanges in [true, false]) {
    final sent = offersChanges ? 'changes and feedback' : 'feedback';
    testWidgets('TC-REP-R203-02 a ticked box sends the consent to $sent, and '
        'only on Allow', (tester) async {
      repository
        ..offersChanges = offersChanges
        ..offersFeedback = true;
      await onAPhone(tester);
      await pump(tester);

      await tester.tap(find.text(feedbackLabel));
      await tester.pump();
      expect(repository.posted, isEmpty);
      await tester.tap(button('Allow'));
      await tester.pumpAndSettle();

      expect(repository.posted, ['allow req1 with $sent']);
    });
  }

  testWidgets('TC-REP-R204-02 the MCQ box is offered unticked, and only a '
      'ticked box sends the consent', (tester) async {
    const label =
        'Also let it save draft translations of MCQs. A person approves each '
        'one in TSR before a class gets it.';
    repository.offersMcqs = true;
    await onAPhone(tester);
    await pump(tester);

    final box = tester.widget<CheckboxListTile>(
      find.widgetWithText(CheckboxListTile, label),
    );
    expect(box.value, isFalse);

    await tester.tap(find.text(label));
    await tester.pump();
    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['allow req1 with mcqs']);
  });

  PermissionsState holding(List<String> held) => PermissionsState(
    payload: PermissionsPayload.fromJson({
      'permissions': held,
      'scopes': <String, dynamic>{},
      'navigation': <String, dynamic>{},
    }),
  );

  const forTranslator =
      'Claude Code wants to connect to TSR as you. It can read the standard '
      'MCQs you may translate. What it reads goes to the company behind that '
      'app. TSR keeps what was asked, not the answers. It cannot send '
      'messages.';

  testWidgets(
    'TC-REP-R207-02 a person who may not open reports is told the app '
    'reads the MCQs they may translate',
    (tester) async {
      permissions = holding(['standard-mcqs:review:all']);
      repository.offersMcqs = true;
      await onAPhone(tester);
      await pump(tester);

      expect(words(forTranslator), findsOneWidget);
      expect(words(binding), findsNothing);
    },
  );

  testWidgets('TC-REP-R207-02 a person who may open reports is told the same '
      'as before', (tester) async {
    permissions = holding(['reports:read:gender', 'standard-mcqs:review:all']);
    await onAPhone(tester);
    await pump(tester);

    expect(words(binding), findsOneWidget);
    expect(words(forTranslator), findsNothing);
  });

  testWidgets('TC-REP-R203-02 where feedback is not offered there is no box', (
    tester,
  ) async {
    await pump(tester);

    expect(find.byType(CheckboxListTile), findsNothing);
    expect(find.text(withoutIt), findsNothing);
    expect(words(binding), findsOneWidget);
  });

  testWidgets('TC-REP-R83-01 TC-REP-R131-01 shows the binding words and who '
      'is signed in, and allows nothing by itself', (tester) async {
    await pump(tester);

    expect(find.text(binding, findRichText: true), findsOneWidget);
    expect(find.text(warning), findsOneWidget);
    expect(
      find.text('Signed in as Member 1 (member1@example.invalid)'),
      findsOneWidget,
    );
    expect(button('Allow'), findsOneWidget);
    expect(button('Cancel'), findsOneWidget);
    expect(repository.asked, ['request req1']);
    expect(repository.posted, isEmpty);
    expect(opened, isEmpty);
  });

  for (final choice in {'Allow': 'allow', 'Cancel': 'refuse'}.entries) {
    testWidgets('TC-REP-R83-01 ${choice.key} posts once however often it is '
        'pressed, then goes to the redirect', (tester) async {
      await pump(tester);
      repository.hold = Completer<void>();

      await tester.tap(button(choice.key));
      await tester.tap(button(choice.key));
      await tester.pump();
      await tester.tap(button('Allow'), warnIfMissed: false);
      await tester.tap(button('Cancel'), warnIfMissed: false);
      repository.hold!.complete();
      await tester.pumpAndSettle();

      expect(repository.posted, ['${choice.value} req1']);
      expect(opened, [Uri.parse(repository.redirect)]);
      expect(button('Allow'), findsNothing);
      expect(find.textContaining('Going back to your AI app'), findsOneWidget);
    });
  }

  for (final refusal in {
    404: 'This request has expired or was already used.',
    403: 'This account may not connect an AI app.',
  }.entries) {
    testWidgets('TC-REP-R83-01 a ${refusal.key} on opening is said plainly, '
        'with no redirect', (tester) async {
      repository.readError = ApiException('x', refusal.key);
      await pump(tester);

      expect(find.textContaining(refusal.value), findsOneWidget);
      expect(button('Allow'), findsNothing);
      expect(find.text('Retry'), findsNothing);
      expect(opened, isEmpty);
    });

    testWidgets('TC-REP-R83-01 a ${refusal.key} on Allow is said plainly, '
        'with no redirect', (tester) async {
      await pump(tester);
      repository.postError = ApiException('x', refusal.key);

      await tester.tap(button('Allow'));
      await tester.pumpAndSettle();

      expect(find.textContaining(refusal.value), findsOneWidget);
      expect(button('Allow'), findsNothing);
      expect(opened, isEmpty);
    });
  }

  testWidgets('TC-REP-R83-01 a network error on opening offers Retry', (
    tester,
  ) async {
    repository.readError = const ApiException('down', 0);
    await pump(tester);

    expect(button('Allow'), findsNothing);
    repository.readError = null;
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();

    expect(button('Allow'), findsOneWidget);
    expect(opened, isEmpty);
  });

  testWidgets('TC-REP-R83-01 a network error on Allow keeps the buttons, with '
      'no redirect', (tester) async {
    await pump(tester);
    repository.postError = const ApiException('down', 0);

    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(
      find.textContaining('check your internet connection'),
      findsOneWidget,
    );
    expect(button('Allow'), findsOneWidget);
    expect(opened, isEmpty);
  });

  for (final bad in ['javascript:alert(1)', 'data:text/html,x', '', '/home']) {
    testWidgets('TC-REP-R83-01 a redirect of "$bad" is not opened', (
      tester,
    ) async {
      await pump(tester);
      repository.redirect = bad;

      await tester.tap(button('Allow'));
      await tester.pumpAndSettle();

      expect(opened, isEmpty);
      expect(find.textContaining('Could not go back'), findsOneWidget);
    });
  }

  testWidgets('TC-REP-R83-01 a redirect the device cannot open is said', (
    tester,
  ) async {
    opens = false;
    await pump(tester);

    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(find.textContaining('Could not go back'), findsOneWidget);
    expect(button('Allow'), findsNothing);
  });

  testWidgets('TC-REP-R83-01 a launch that fails outright after Allow ends '
      'the page, as the request is used', (tester) async {
    openError = PlatformException(code: 'no-browser');
    await pump(tester);

    await tester.tap(button('Allow'));
    await tester.pumpAndSettle();

    expect(find.textContaining('Could not go back'), findsOneWidget);
    expect(button('Allow'), findsNothing);
  });

  for (final request in <String?>[null, '', '..', 'a/b', 'a?b']) {
    testWidgets('TC-REP-R83-01 a request id of "$request" asks nothing', (
      tester,
    ) async {
      await pump(tester, request: request);

      expect(repository.asked, isEmpty);
      expect(find.textContaining('expired or was already'), findsOneWidget);
    });
  }

  testWidgets('TC-REP-R83-01 using another account signs out', (tester) async {
    await pump(tester);

    await tester.tap(find.text('Use another account'));
    await tester.pump();

    expect(auth.signOuts, 1);
    expect(repository.posted, isEmpty);
  });
}

class _Permissions extends StateNotifier<PermissionsState>
    implements PermissionsNotifier {
  _Permissions(super.state);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
