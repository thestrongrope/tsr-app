import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/version/version_provider.dart';
import 'package:the_strong_rope/features/auth/models/auth_state.dart';
import 'package:the_strong_rope/features/calendar/calendar_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/feedback/providers/feedback_queue_provider.dart';
import 'package:the_strong_rope/features/notifications/providers/notification_target.dart';
import 'package:the_strong_rope/main.dart';

class _Online extends OfflineNotifier {
  @override
  bool build() => false;
}

class _EmptyConductionQueue extends ConductionQueueNotifier {
  @override
  build() => [];
}

class _EmptyFeedbackQueue extends FeedbackQueueNotifier {
  @override
  build() => [];
}

class _EmptyCalendar extends CalendarNotifier {
  @override
  build() => const AsyncValue.data(null);
}

Future<void> open(WidgetTester t, String l) async {
  await t.binding.defaultBinaryMessenger.handlePlatformMessage(
    'flutter/navigation',
    const JSONMethodCodec().encodeMethodCall(
      MethodCall('pushRouteInformation', {'location': l, 'state': null}),
    ),
    (_) {},
  );
  await t.pump();
}

/// Start-up links with the real redirect rules and a router of plain pages.
void main() {
  late Completer<void> init;
  late Completer<VersionCheck> ver;
  late ValueNotifier<AuthState> auth;
  late ProviderContainer c;
  Future<void> start(WidgetTester t) async {
    init = Completer();
    ver = Completer();
    auth = ValueNotifier(const AuthState(status: AuthStatus.loading));
    c = ProviderContainer(
      retry: (_, _) => null,
      overrides: [
        appInitializationProvider.overrideWith((_) => init.future),
        versionCheckProvider.overrideWith((_) => ver.future),
        isOfflineProvider.overrideWith(_Online.new),
        conductionQueueProvider.overrideWith(_EmptyConductionQueue.new),
        feedbackQueueProvider.overrideWith(_EmptyFeedbackQueue.new),
        calendarProvider.overrideWith(_EmptyCalendar.new),
        notificationTapProvider.overrideWithValue(null),
        routerProvider.overrideWith(
          (ref) => GoRouter(
            initialLocation: '/',
            refreshListenable: auth,
            redirect: (_, s) =>
                handleRedirect(ref, auth.value, PermissionsState(), s),
            routes: [
              for (final p in [
                '/',
                '/home',
                '/login',
                '/join/:c',
                '/articles/:c',
                '/classes',
              ])
                GoRoute(
                  path: p,
                  builder: (_, s) => Scaffold(body: Text('AT ${s.uri}')),
                ),
            ],
            errorBuilder: (_, s) => Scaffold(body: Text('ERR ${s.uri}')),
          ),
        ),
      ],
    );
    addTearDown(c.dispose);
    await t.pumpWidget(
      UncontrolledProviderScope(container: c, child: const TSRApp()),
    );
  }

  Future<void> ready(WidgetTester t) async {
    init.complete();
    await t.pump();
    await t.pump();
    await t.pump();
    auth.value = const AuthState(status: AuthStatus.unauthenticated);
    await t.pumpAndSettle();
  }

  testWidgets('the newest link wins over the one that launched the app', (
    t,
  ) async {
    // Android starts the router at the link that launched the app.
    t.platformDispatcher.defaultRouteNameTestValue = '/join/A';
    addTearDown(t.platformDispatcher.clearDefaultRouteNameTestValue);
    await start(t);
    t.takeException();
    await open(t, '/join/B');

    await ready(t);

    expect(find.text('AT /join/B'), findsOneWidget);
  });

  testWidgets('a full link in start-up opens, and so does the next one', (
    t,
  ) async {
    await start(t);
    await open(t, 'https://thestrongrope.com/join/B?x=1');
    await ready(t);
    expect(find.text('AT /join/B?x=1'), findsOneWidget);

    await open(t, 'https://thestrongrope.com/articles/later');
    await t.pumpAndSettle();
    expect(find.textContaining('/articles/later'), findsOneWidget);
  });
}
