import 'package:dio/dio.dart';
import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_core_platform_interface/test.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/features/notifications/presentation/notification_permission_screen.dart';

class _Adapter implements HttpClientAdapter {
  final List<RequestOptions> requests = [];
  int status = 200;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString('{}', status);
  }

  @override
  void close({bool force = false}) {}
}

/// Crashlytics reads its setting here when a failed API call is reported.
class _FirebaseWithCrashlytics extends MockFirebaseApp {
  @override
  Future<List<CoreInitializeResponse>> initializeCore() async => [
    for (final app in await super.initializeCore())
      CoreInitializeResponse(
        name: app.name,
        options: app.options,
        pluginConstants: {
          'plugins.flutter.io/firebase_crashlytics': {
            'isCrashlyticsCollectionEnabled': false,
          },
        },
      ),
  ];
}

void _mockChannel(String name, Future<Object?> Function(MethodCall) handler) {
  TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
      .setMockMethodCallHandler(MethodChannel(name), handler);
}

/// Whether the token fetch fails, as it does with no Google Play services.
bool _tokenFails = false;

void main() {
  late _Adapter api;

  setUpAll(() async {
    TestWidgetsFlutterBinding.ensureInitialized();
    TestFirebaseCoreHostApi.setUp(_FirebaseWithCrashlytics());
    await Firebase.initializeApp();
    AndroidFlutterLocalNotificationsPlugin.registerWith();
    _mockChannel(
      'dexterous.com/flutter/local_notifications',
      (call) async => call.method == 'initialize' ? true : null,
    );
    _mockChannel(
      'plugins.it_nomads.com/flutter_secure_storage',
      (call) async => null,
    );
    for (final method in ['log', 'recordError']) {
      TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMessageHandler(
            'dev.flutter.pigeon.firebase_crashlytics_platform_interface'
            '.FirebaseCrashlyticsHostApi.$method',
            (_) async => const StandardMessageCodec().encodeMessage([null]),
          );
    }
    _mockChannel('plugins.flutter.io/firebase_messaging', (call) async {
      if (call.method == 'Messaging#requestPermission') {
        return {'authorizationStatus': 1};
      }
      if (call.method != 'Messaging#getToken') return null;
      if (_tokenFails) throw PlatformException(code: 'unavailable');
      return {'token': 'synthetic-device-token-0001'};
    });
    ApiClient().initialize();
  });

  setUp(() => ApiClient().dio.httpClientAdapter = api = _Adapter());

  Future<void> tapEnable(WidgetTester t) async {
    // A phone held upright: the screen does not fit the default test window.
    t.view.physicalSize = const Size(430, 932);
    t.view.devicePixelRatio = 1;
    addTearDown(t.view.reset);
    final router = GoRouter(
      routes: [
        GoRoute(
          path: '/',
          builder: (_, _) => const NotificationPermissionScreen(),
        ),
        GoRoute(path: '/home', builder: (_, _) => const Scaffold()),
      ],
    );
    addTearDown(router.dispose);
    await t.pumpWidget(
      ProviderScope(child: MaterialApp.router(routerConfig: router)),
    );
    await t.pumpAndSettle();
    await t.tap(find.text('Enable Notifications'));
    // The API call runs on real timers, and the button spins meanwhile.
    for (var i = 0; i < 20; i++) {
      await t.runAsync(
        () => Future<void>.delayed(const Duration(milliseconds: 10)),
      );
      await t.pump(const Duration(milliseconds: 100));
    }
  }

  testWidgets('a token that cannot be fetched is not reported as success', (
    t,
  ) async {
    _tokenFails = true;
    await tapEnable(t);

    expect(find.text('Notifications enabled successfully!'), findsNothing);
    expect(find.textContaining('Could not enable'), findsOneWidget);
    expect(api.requests, isEmpty);
  });

  testWidgets('a fetched token is registered once and reported', (t) async {
    _tokenFails = false;
    await tapEnable(t);

    expect(find.text('Notifications enabled successfully!'), findsOneWidget);
    expect(api.requests, hasLength(1));
  });

  testWidgets('a server that refuses the token is not reported as success', (
    t,
  ) async {
    _tokenFails = false;
    api.status = 500;
    await tapEnable(t);

    expect(find.text('Notifications enabled successfully!'), findsNothing);
    expect(find.textContaining('Could not enable'), findsOneWidget);
    expect(api.requests, isNotEmpty);
  });
}
