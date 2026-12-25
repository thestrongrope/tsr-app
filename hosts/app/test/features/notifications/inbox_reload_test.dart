import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/router/app_router.dart';
import 'package:the_strong_rope/core/services/notification_service.dart';
import 'package:the_strong_rope/features/auth/providers/auth_provider.dart';
import 'package:the_strong_rope/features/notifications/presentation/user_notifications_screen.dart';
import 'package:the_strong_rope/features/notifications/providers/notification_target.dart';
import 'package:the_strong_rope/features/notifications/providers/user_notifications_provider.dart';

/// The inbox shows a message that arrived after it was last loaded (#437).

/// A server whose inbox grows, newest first, as the real one answers.
class _Server extends UserNotificationsNotifier {
  final List<String> titles = ['Older message'];
  final List<int> asked = [];

  /// When set, an answer waits for it.
  Completer<void>? hold;

  @override
  Future<void> fetchUnreadCount() async {}

  @override
  Future<Map<String, dynamic>> fetchPage(int offset) async {
    asked.add(offset);
    final rows = titles.skip(offset).toList();
    await hold?.future;
    return {
      'notifications': [
        for (final title in rows)
          {
            'id': titles.length - titles.indexOf(title),
            'title': title,
            'body': _body,
            'sentAt': '2026-10-20T10:00:00',
            'isRead': true,
          },
      ],
      'total': titles.length,
      'unread_count': 0,
    };
  }
}

final _body =
    'Thank you for your feedback: "${'a long line of feedback ' * 20}". '
    'The end of the note.';

class _Taps implements NotificationTapSource {
  final controller = StreamController<NotificationTap>.broadcast();

  @override
  Stream<NotificationTap> get taps => controller.stream;

  @override
  NotificationTap? takePendingTap() => null;
}

void main() {
  Future<({_Server server, _Taps taps, GoRouter router})> pump(
    WidgetTester tester,
  ) async {
    final server = _Server();
    final taps = _Taps();
    addTearDown(taps.controller.close);
    final router = GoRouter(
      navigatorKey: rootNavigatorKey,
      initialLocation: '/home',
      routes: [
        GoRoute(path: '/home', builder: (_, _) => const Text('home')),
        GoRoute(
          path: '/notifications',
          builder: (_, _) => const UserNotificationsScreen(),
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          currentUserProvider.overrideWithValue(null),
          userNotificationsProvider.overrideWith(() => server),
          notificationTapSourceProvider.overrideWithValue(taps),
        ],
        child: Consumer(
          builder: (context, ref, _) {
            ref.watch(notificationTapProvider);
            return MaterialApp.router(routerConfig: router);
          },
        ),
      ),
    );
    await tester.pumpAndSettle();
    return (server: server, taps: taps, router: router);
  }

  testWidgets('opened again, it loads the first page and shows it once', (
    tester,
  ) async {
    final app = await pump(tester);
    app.router.go('/notifications');
    await tester.pumpAndSettle();
    app.router.go('/home');
    await tester.pumpAndSettle();
    app.server.titles.insert(0, 'Your feedback to TSR');

    app.router.go('/notifications');
    await tester.pumpAndSettle();

    expect(app.server.asked, [0, 0]);
    expect(find.text('Your feedback to TSR'), findsOneWidget);
    expect(find.text('Older message'), findsOneWidget);
  });

  testWidgets('a tapped push reloads an inbox that is already open', (
    tester,
  ) async {
    final app = await pump(tester);
    app.router.go('/notifications');
    await tester.pumpAndSettle();
    app.server.titles.insert(0, 'Your feedback to TSR');

    app.taps.controller.add(
      const NotificationTap(
        data: {'type': 'feedback_handled', 'action_link': '/notifications'},
        title: 'Your feedback to TSR',
        body: 'Short',
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Your feedback to TSR'), findsOneWidget);
    expect(find.text('Older message'), findsOneWidget);
  });

  testWidgets('a push tapped during a load is not lost', (tester) async {
    final app = await pump(tester);
    app.router.go('/notifications');
    await tester.pumpAndSettle();
    final hold = app.server.hold = Completer<void>();
    unawaited(app.server.fetchNotifications());
    app.server.titles.insert(0, 'Your feedback to TSR');

    app.taps.controller.add(
      const NotificationTap(
        data: {'type': 'feedback_handled', 'action_link': '/notifications'},
        title: 'Your feedback to TSR',
        body: 'Short',
      ),
    );
    await tester.pump();
    app.server.hold = null;
    hold.complete();
    await tester.pumpAndSettle();

    expect(find.text('Your feedback to TSR'), findsOneWidget);
    expect(find.text('Older message'), findsOneWidget);
  });

  testWidgets('a tapped message shows its whole text', (tester) async {
    final app = await pump(tester);
    app.router.go('/notifications');
    await tester.pumpAndSettle();

    await tester.tap(find.text('Older message'));
    await tester.pumpAndSettle();

    final shown = tester.widgetList<Text>(find.text(_body));
    expect(shown.where((t) => t.maxLines == null), hasLength(1));
  });
}
