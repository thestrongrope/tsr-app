import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/router/route_config.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/connected_apps/providers/connected_apps_provider.dart';
import 'package:the_strong_rope/features/connected_apps/screens/connected_apps_screen.dart';
import 'package:the_strong_rope/features/connected_apps/screens/connected_changes_screen.dart';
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

  testWidgets('TC-REP-R180 only a super admin is offered the changes made', (
    tester,
  ) async {
    await pump(tester, const ConnectedAppsScreen());
    expect(find.text('Changes made by AI apps'), findsNothing);
    expect(repository.asked, isNot(contains('changes 1')));
  });

  testWidgets('TC-REP-R180 a super admin opens the changes made', (
    tester,
  ) async {
    final router = GoRouter(
      initialLocation: AppRoutes.connectedApps,
      routes: [
        GoRoute(
          path: AppRoutes.connectedApps,
          builder: (_, _) => const ConnectedAppsScreen(),
        ),
        GoRoute(
          path: AppRoutes.connectedChanges,
          builder: (_, _) => const ConnectedChangesScreen(),
        ),
      ],
    );
    addTearDown(router.dispose);
    await tester.binding.setSurfaceSize(const Size(600, 2000));
    addTearDown(() => tester.binding.setSurfaceSize(null));
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          authStateProvider.overrideWith((ref) => auth),
          connectedAppsRepositoryProvider.overrideWithValue(repository),
          capabilitiesProvider.overrideWithValue(
            capabilities(superAdmin: true),
          ),
        ],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Changes made by AI apps'));
    await tester.pumpAndSettle();

    expect(
      find.text('No changes have been made by an AI app yet.'),
      findsOneWidget,
    );
    expect(repository.asked, contains('changes 1'));
  });

  testWidgets('TC-REP-R85-01 a load failure offers Retry', (tester) async {
    repository.readError = const ApiException('down', 0);
    await pump(tester, const ConnectedAppsScreen());

    repository.readError = null;
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();

    expect(find.text('Claude Code'), findsOneWidget);
  });
}
