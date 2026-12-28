import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/providers/connected_apps_provider.dart';
import 'package:the_strong_rope/features/connected_apps/screens/connected_apps_screen.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';
import 'package:the_strong_rope/features/profile/presentation/me_screen.dart';

import 'fakes.dart';

/// TC-REP-R85-01 (app part): a person sees and ends their own connections;
/// a super admin sees and ends anyone's.
void main() {
  late FakeAuth auth;
  late FakeRepository repository;

  setUp(() {
    auth = FakeAuth();
    repository = FakeRepository()
      ..apps = [app(1, 'Claude Code', lastUsed: DateTime.utc(2026, 12, 29, 12))]
      ..everyones = [app(1, 'Claude Code', person: 'Member 1')];
  });

  Capabilities capabilities({required bool superAdmin}) => Capabilities.of(
    payload: PermissionsPayload(
      version: 4,
      permissions: [if (superAdmin) 'permissions:manage:all'],
      scopes: const PermissionScopes(),
      issuedAt: '',
    ),
    classes: const [],
  );

  Future<void> pump(
    WidgetTester tester,
    Widget screen, {
    bool superAdmin = false,
  }) async {
    await tester.binding.setSurfaceSize(const Size(600, 2000));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStateProvider.overrideWith((ref) => auth),
          connectedAppsRepositoryProvider.overrideWithValue(repository),
          capabilitiesProvider.overrideWithValue(
            capabilities(superAdmin: superAdmin),
          ),
          unreadNotificationCountProvider.overrideWithValue(0),
        ],
        child: MaterialApp(home: screen),
      ),
    );
    await tester.pumpAndSettle();
  }

  testWidgets('TC-REP-R85-01 Me offers Connected apps only when the server '
      'says the person can connect', (tester) async {
    await pump(tester, const MeScreen());
    expect(find.text('Connected apps'), findsOneWidget);
  });

  testWidgets('TC-REP-R85-01 cannot connect: no entry', (tester) async {
    repository
      ..canConnect = false
      ..apps = [];
    await pump(tester, const MeScreen());
    expect(find.text('Connected apps'), findsNothing);
  });

  testWidgets('TC-REP-R85-01 cannot connect any more: the entry stays while an '
      'app is connected, to end it', (tester) async {
    repository.canConnect = false;
    await pump(tester, const MeScreen());
    expect(find.text('Connected apps'), findsOneWidget);
  });

  testWidgets('TC-REP-R85-01 a super admin who cannot connect still reaches '
      'everyone\'s', (tester) async {
    repository
      ..canConnect = false
      ..apps = [];
    await pump(tester, const MeScreen(), superAdmin: true);
    expect(find.text('Connected apps'), findsOneWidget);
  });

  testWidgets('TC-REP-R85-01 404, the feature off: no entry and no error', (
    tester,
  ) async {
    repository.readError = const ApiException('Not Found', 404);
    await pump(tester, const MeScreen());

    expect(find.text('Connected apps'), findsNothing);
    expect(find.textContaining('Not Found'), findsNothing);
    expect(tester.takeException(), isNull);
  });

  testWidgets('TC-REP-R85-01 lists the apps with their dates and the address '
      'to copy', (tester) async {
    String? copied;
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      SystemChannels.platform,
      (call) async {
        if (call.method == 'Clipboard.setData') {
          copied = (call.arguments as Map)['text'] as String;
        }
        return null;
      },
    );
    addTearDown(
      () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
        SystemChannels.platform,
        null,
      ),
    );
    await pump(tester, const ConnectedAppsScreen());

    expect(find.text('https://api.example.invalid/mcp'), findsOneWidget);
    expect(find.textContaining('In Claude or ChatGPT'), findsOneWidget);
    expect(find.text('Claude Code'), findsOneWidget);
    expect(
      find.text('Connected 28 Dec 2026. Last used 29 Dec 2026.'),
      findsOneWidget,
    );
    expect(find.text("Everyone's"), findsNothing);
    expect(repository.asked, isNot(contains('everyone')));

    await tester.tap(find.byTooltip('Copy address'));
    await tester.pumpAndSettle();
    expect(copied, 'https://api.example.invalid/mcp');
    expect(find.text('Address copied'), findsOneWidget);
  });

  testWidgets('TC-REP-R85-01 Disconnect asks first; only a yes ends it', (
    tester,
  ) async {
    await pump(tester, const ConnectedAppsScreen());

    await tester.tap(find.text('Disconnect'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(repository.posted, isEmpty);

    await tester.tap(find.text('Disconnect'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Disconnect'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['disconnect 1']);
    expect(find.text('No apps are connected.'), findsOneWidget);
  });

  testWidgets('TC-REP-R85-01 a failed Disconnect says why and keeps the app', (
    tester,
  ) async {
    await pump(tester, const ConnectedAppsScreen());
    repository.postError = const ApiException('down', 0);

    await tester.tap(find.text('Disconnect'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Disconnect'));
    await tester.pumpAndSettle();

    expect(
      find.textContaining('check your internet connection'),
      findsOneWidget,
    );
    expect(find.text('Claude Code'), findsOneWidget);
  });

  testWidgets('TC-REP-R85-01 one already gone is said and the list is read '
      'again', (tester) async {
    await pump(tester, const ConnectedAppsScreen());
    repository.postError = const ApiException('Not Found', 404);

    await tester.tap(find.text('Disconnect'));
    await tester.pumpAndSettle();
    repository.apps = [];
    await tester.tap(find.widgetWithText(FilledButton, 'Disconnect'));
    await tester.pumpAndSettle();

    expect(find.textContaining('already disconnected'), findsOneWidget);
    expect(find.text('No apps are connected.'), findsOneWidget);
  });

  testWidgets("TC-REP-R85-01 a super admin ends anyone's", (tester) async {
    repository
      ..apps = []
      ..everyones = [app(7, 'ChatGPT', person: 'Member 2')];
    await pump(tester, const ConnectedAppsScreen(), superAdmin: true);

    expect(find.text("Everyone's"), findsOneWidget);
    expect(find.text('Member 2'), findsOneWidget);
    await tester.tap(find.text('Disconnect'));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Disconnect'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['disconnect-any 7']);
    expect(find.text('Member 2'), findsNothing);
  });

  testWidgets('TC-REP-R85-01 a load failure offers Retry', (tester) async {
    repository.readError = const ApiException('down', 0);
    await pump(tester, const ConnectedAppsScreen());

    repository.readError = null;
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();

    expect(find.text('Claude Code'), findsOneWidget);
  });

  final studentSwitch = find.widgetWithText(
    SwitchListTile,
    'Student attendance',
  );
  bool isOn(WidgetTester tester) =>
      tester.widget<SwitchListTile>(studentSwitch).value;

  Future<void> pumpStudents(WidgetTester tester, {bool allowed = false}) {
    repository
      ..students = true
      ..apps = [app(1, 'Claude Code', students: allowed)];
    return pump(tester, const ConnectedAppsScreen());
  }

  testWidgets('TC-REP-R118-03 turning it on says what is shared, names the '
      'app, and Allow saves it', (tester) async {
    await pumpStudents(tester);
    expect(isOn(tester), isFalse);

    await tester.tap(studentSwitch);
    await tester.pumpAndSettle();

    Finder said(String text) => find.descendant(
      of: find.byType(AlertDialog),
      matching: find.textContaining(text),
    );
    expect(
      said(
        'Claude Code may ask for the attendance of one student or one class '
        'at a time, only for students whose report you may open.',
      ),
      findsOneWidget,
    );
    expect(
      said(
        "The students' names and attendance, children's too, go to the "
        'company behind Claude Code, and TSR cannot take them back.',
      ),
      findsOneWidget,
    );
    expect(
      said(
        'When part of a name matches several students, it is given up to 10 '
        'names with their class codes.',
      ),
      findsOneWidget,
    );
    expect(
      said('You can switch this off here at any time, for what comes after.'),
      findsOneWidget,
    );
    expect(repository.posted, isEmpty);

    await tester.tap(find.widgetWithText(FilledButton, 'Allow'));
    await tester.pumpAndSettle();

    expect(repository.posted, ['allow-students 1']);
    expect(isOn(tester), isTrue);
  });

  testWidgets('TC-REP-R118-04 Cancel sends nothing and leaves it off', (
    tester,
  ) async {
    await pumpStudents(tester);

    await tester.tap(studentSwitch);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();

    expect(repository.posted, isEmpty);
    expect(isOn(tester), isFalse);
  });

  testWidgets('TC-REP-R118-05 turning it off asks nothing', (tester) async {
    await pumpStudents(tester, allowed: true);

    await tester.tap(studentSwitch);
    await tester.pumpAndSettle();

    expect(find.byType(AlertDialog), findsNothing);
    expect(repository.posted, ['stop-students 1']);
    expect(isOn(tester), isFalse);
  });

  testWidgets('TC-REP-R118-06 a failure puts the switch back and says why', (
    tester,
  ) async {
    await pumpStudents(tester);
    repository.postError = const ApiException('down', 0);

    await tester.tap(studentSwitch);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Allow'));
    await tester.pumpAndSettle();

    expect(
      find.textContaining('check your internet connection'),
      findsOneWidget,
    );
    expect(isOn(tester), isFalse);
    expect(tester.widget<SwitchListTile>(studentSwitch).onChanged, isNotNull);
  });

  testWidgets('TC-REP-R118-07 a 404 reads the list again', (tester) async {
    await pumpStudents(tester);
    repository.postError = const ApiException('Not Found', 404);

    await tester.tap(studentSwitch);
    await tester.pumpAndSettle();
    repository.apps = [];
    await tester.tap(find.widgetWithText(FilledButton, 'Allow'));
    await tester.pumpAndSettle();

    expect(find.text('No apps are connected.'), findsOneWidget);
    expect(find.byType(SnackBar), findsOneWidget);
  });

  testWidgets('TC-REP-R118-08 a second press while saving does nothing', (
    tester,
  ) async {
    await pumpStudents(tester, allowed: true);
    repository.hold = Completer<void>();

    await tester.tap(studentSwitch);
    await tester.tap(studentSwitch);
    await tester.pump();
    await tester.tap(studentSwitch);
    repository.hold!.complete();
    await tester.pumpAndSettle();

    expect(repository.posted, ['stop-students 1']);
  });

  testWidgets('TC-REP-R119-01 not offered to a person who may not allow it', (
    tester,
  ) async {
    await pump(tester, const ConnectedAppsScreen());

    expect(find.text('Student attendance'), findsNothing);
  });

  testWidgets('TC-REP-R119-02 allowed before and no longer offered: it can '
      'only be switched off', (tester) async {
    repository.apps = [app(1, 'Claude Code', students: true)];
    await pump(tester, const ConnectedAppsScreen());
    expect(isOn(tester), isTrue);

    await tester.tap(studentSwitch);
    await tester.pumpAndSettle();

    expect(repository.posted, ['stop-students 1']);
    expect(studentSwitch, findsNothing);
  });

  testWidgets("TC-REP-R118-09 everyone's says where it is allowed, with no "
      'switch', (tester) async {
    repository
      ..apps = []
      ..everyones = [
        app(7, 'ChatGPT', person: 'Member 2', students: true),
        app(8, 'Claude Code', person: 'Member 3'),
      ];
    await pump(tester, const ConnectedAppsScreen(), superAdmin: true);

    expect(find.text('May ask about student attendance'), findsOneWidget);
    expect(find.byType(SwitchListTile), findsNothing);
  });
}
