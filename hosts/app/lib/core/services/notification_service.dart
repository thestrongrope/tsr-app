import 'dart:async';
import 'dart:convert';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

import '../../features/notifications/providers/notification_target.dart'
    show NotificationTapSource;
import '../network/api_client.dart';
import 'reminder_telemetry.dart';
import 'app_analytics.dart';

/// Top-level function to handle background messages
/// Must be a top-level function (not a class method) for iOS/Android background handler
@pragma('vm:entry-point')
Future<void> firebaseMessagingBackgroundHandler(RemoteMessage message) async {
  // Release builds log nothing: title, body and data are member content.
  if (kReleaseMode) return;
  debugPrint('📩 Background message received: ${message.messageId}');
  debugPrint('📩 Title: ${message.notification?.title}');
  debugPrint('📩 Body: ${message.notification?.body}');
  debugPrint('📩 Data: ${message.data}');
}

/// A notification the member tapped: what it carried and its text, so the app
/// can open its target or, failing that, show what it said.
class NotificationTap {
  const NotificationTap({
    required this.data,
    required this.title,
    required this.body,
  });

  final Map<String, dynamic> data;
  final String title;
  final String body;
}

/// Asks for push permission and, once it is granted, registers this device's
/// token with the server. Returns whether the server took it.
///
/// [onGranted] runs before the token is fetched and sent, so a slow network
/// does not hold up the handling of a tapped notification.
///
/// There is deliberately no time limit: the OS dialog waits on the member, and
/// an Allow tapped late must still register the device. [isCurrent] turns false
/// when the member signs out meanwhile: a token fetched after that would tie
/// this phone to the member who left, so it is not registered.
Future<bool> enablePush({
  required Future<AuthorizationStatus> Function() requestPermission,
  required void Function() onGranted,
  required Future<String?> Function() getToken,
  required Future<bool> Function(String token) register,
  required bool Function() isCurrent,
}) async {
  final status = await requestPermission();
  if (status != AuthorizationStatus.authorized &&
      status != AuthorizationStatus.provisional) {
    return false;
  }
  if (!isCurrent()) return false;
  onGranted();
  final token = await getToken();
  if (token == null || !isCurrent()) return false;
  return register(token);
}

/// Payload keys a local notification uses to carry its own text.
const notificationPayloadTitleKey = 'notification_title';
const notificationPayloadBodyKey = 'notification_body';

/// Notification Service
/// Handles Firebase Cloud Messaging (FCM) for push notifications
class NotificationService implements NotificationTapSource {
  static final NotificationService _instance = NotificationService._internal();
  factory NotificationService() => _instance;
  NotificationService._internal();

  // Read on first use, so ending a session needs no Firebase.
  late final FirebaseMessaging _messaging = FirebaseMessaging.instance;
  final FlutterLocalNotificationsPlugin _localNotifications =
      FlutterLocalNotificationsPlugin();

  /// Exposed so [ScheduledNotificationService] can share the same plugin
  /// instance (avoids double-initialization of local notifications).
  FlutterLocalNotificationsPlugin get localNotificationsPlugin =>
      _localNotifications;

  /// Query the OS each time; app preferences cannot tell whether alerts are blocked.
  Future<bool> areNotificationsEnabled() async {
    final android = _localNotifications
        .resolvePlatformSpecificImplementation<
          AndroidFlutterLocalNotificationsPlugin
        >();
    if (android != null) {
      return await android.areNotificationsEnabled() ?? false;
    }
    final settings = await _messaging.getNotificationSettings();
    return settings.authorizationStatus == AuthorizationStatus.authorized ||
        settings.authorizationStatus == AuthorizationStatus.provisional;
  }

  // Notification taps. The stream is broadcast and drops events nobody listens
  // to, so a tap that arrives first (a cold start) is kept for the first
  // listener.
  final _notificationTapController =
      StreamController<NotificationTap>.broadcast();
  NotificationTap? _pendingTap;

  @override
  Stream<NotificationTap> get taps => _notificationTapController.stream;

  @override
  NotificationTap? takePendingTap() {
    final tap = _pendingTap;
    _pendingTap = null;
    return tap;
  }

  void _emitTap(NotificationTap tap) {
    if (_notificationTapController.hasListener) {
      _notificationTapController.add(tap);
    } else {
      _pendingTap = tap;
    }
  }

  // Store the latest FCM token
  String? _currentToken;
  String? get currentToken => _currentToken;

  bool _isInitialized = false;
  bool _pushHandlersStarted = false;
  Future<bool>? _pushSetup;

  /// Counts sign-outs, so a setup begun before one does not finish after it.
  int _session = 0;

  @visibleForTesting
  int get sessionsEnded => _session;

  /// Initialize the notification service.
  ///
  /// Startup calls this with [requestPermission] `false`: it sets up the local
  /// notifications plugin and the Android channel (which
  /// [ScheduledNotificationService] needs) without showing the OS prompt. The
  /// prompt is one-shot on iOS, so asking before the explainer screen has made
  /// the case for it means a decline there can never be recovered and the
  /// device never registers for push.
  ///
  /// With the default `true` (a signed-in start, each sign-in, the explainer
  /// screen) it asks for permission and, when granted, registers the device
  /// with the server. Once the member has answered, iOS and Android return the
  /// answer without showing the prompt again, so calling it each time is how
  /// the server keeps the current token for whoever is signed in.
  ///
  /// Returns whether this device is registered with the server. Nothing is
  /// thrown: start-up awaits this.
  Future<bool> initialize({bool requestPermission = true}) async {
    try {
      if (!_isInitialized) {
        await _initializeLocalPlugin();
        _isInitialized = true;
      }

      if (!requestPermission) {
        debugPrint('🔔 Local plugin ready; OS prompt deferred to opt-in');
        return false;
      }

      // Calls that overlap share one request, so the OS never sees a second
      // prompt while the first is still on screen.
      final setup = _pushSetup ??= _setUpPush();
      try {
        return await setup;
      } finally {
        if (identical(_pushSetup, setup)) _pushSetup = null;
      }
    } catch (e) {
      debugPrint('❌ Error initializing NotificationService: $e');
      return false;
    }
  }

  Future<bool> _setUpPush() async {
    final session = _session;
    final registered = await enablePush(
      requestPermission: _requestPermission,
      onGranted: _startPushHandlersOnce,
      getToken: _getFCMToken,
      register: ApiClient().registerDevice,
      isCurrent: () => session == _session,
    );
    if (!registered) {
      debugPrint(
        '🔔 Push not set up: no permission or token, signed out, or refused',
      );
      return false;
    }
    debugPrint('✅ NotificationService initialized successfully');
    return true;
  }

  Future<AuthorizationStatus> _requestPermission() async {
    final settings = await _messaging.requestPermission(
      alert: true,
      badge: true,
      sound: true,
      provisional: false,
      announcement: false,
      carPlay: false,
      criticalAlert: false,
    );
    return settings.authorizationStatus;
  }

  void _startPushHandlersOnce() {
    if (_pushHandlersStarted) return;
    _pushHandlersStarted = true;

    // A refreshed token is not sent from here: sign-out deletes the token while
    // the member is still signed in, and a token minted then would register to
    // them. The next signed-in start registers whatever token is current.
    _messaging.onTokenRefresh.listen((newToken) {
      debugPrint('🔄 FCM token refreshed');
      _currentToken = newToken;
    });

    _setupMessageHandlers();
  }

  /// Set up the local notifications plugin and the Android channel. Shows no
  /// OS permission prompt: the Darwin settings below all request nothing.
  Future<void> _initializeLocalPlugin() async {
    // Initialize local notifications plugin
    const androidSettings = AndroidInitializationSettings(
      '@drawable/ic_notification',
    );
    const iosSettings = DarwinInitializationSettings(
      requestAlertPermission: false,
      requestBadgePermission: false,
      requestSoundPermission: false,
    );
    const initSettings = InitializationSettings(
      android: androidSettings,
      iOS: iosSettings,
    );

    await _localNotifications.initialize(
      initSettings,
      onDidReceiveNotificationResponse: _onNotificationTap,
    );

    // A local reminder tapped while the app was closed launches it without
    // calling the handler above.
    final launch = await _localNotifications.getNotificationAppLaunchDetails();
    final launchResponse = launch?.notificationResponse;
    if (launch?.didNotificationLaunchApp == true && launchResponse != null) {
      _onNotificationTap(launchResponse);
    }

    // Create Android notification channel
    const channel = AndroidNotificationChannel(
      'high_importance_channel',
      'High Importance Notifications',
      description: 'This channel is used for important notifications.',
      importance: Importance.high,
    );

    await _localNotifications
        .resolvePlatformSpecificImplementation<
          AndroidFlutterLocalNotificationsPlugin
        >()
        ?.createNotificationChannel(channel);
  }

  /// Get FCM token for this device
  Future<String?> _getFCMToken() async {
    try {
      _currentToken = await _messaging.getToken();
      if (_currentToken != null) {
        debugPrint('📱 FCM Token: ${_currentToken!.substring(0, 20)}...');
      } else {
        debugPrint('⚠️ Failed to get FCM token');
      }
      return _currentToken;
    } catch (e) {
      debugPrint('❌ Error getting FCM token: $e');
      return null;
    }
  }

  /// Get the current FCM token
  /// Returns cached token or fetches a new one if not available
  Future<String?> getToken() async {
    return _currentToken ?? await _getFCMToken();
  }

  /// Setup handlers for different message states
  void _setupMessageHandlers() {
    // Handle foreground messages (when app is open and in use)
    FirebaseMessaging.onMessage.listen(_handleForegroundMessage);

    // Handle notification taps when app is in background
    FirebaseMessaging.onMessageOpenedApp.listen(_handleNotificationTap);

    // Check if app was opened from a terminated state by tapping a notification
    _checkInitialMessage();
  }

  /// Handle messages received while app is in foreground
  void _handleForegroundMessage(RemoteMessage message) {
    debugPrint('📨 Foreground message received');
    if (!kReleaseMode) {
      debugPrint('📨 Title: ${message.notification?.title}');
      debugPrint('📨 Body: ${message.notification?.body}');
      debugPrint('📨 Data: ${message.data}');
    }

    // Show local notification when app is in foreground
    _showLocalNotification(message);
  }

  /// Show local notification
  Future<void> _showLocalNotification(RemoteMessage message) async {
    final notification = message.notification;
    if (notification == null) return;

    const androidDetails = AndroidNotificationDetails(
      'high_importance_channel',
      'High Importance Notifications',
      channelDescription: 'This channel is used for important notifications.',
      importance: Importance.high,
      priority: Priority.high,
      icon: '@drawable/ic_notification',
      playSound: true,
      enableVibration: true,
      enableLights: true,
    );

    const iosDetails = DarwinNotificationDetails(
      presentAlert: true,
      presentBadge: true,
      presentSound: true,
    );

    const details = NotificationDetails(
      android: androidDetails,
      iOS: iosDetails,
    );

    await _localNotifications.show(
      notification.hashCode,
      notification.title,
      notification.body,
      details,
      payload: jsonEncode({
        ...message.data,
        notificationPayloadTitleKey: notification.title ?? '',
        notificationPayloadBodyKey: notification.body ?? '',
      }),
    );
  }

  /// Handle notification tap from local notifications: a push shown while the
  /// app was open, or a scheduled class reminder.
  void _onNotificationTap(NotificationResponse response) {
    if (!kReleaseMode) {
      debugPrint('👆 Local notification tapped: ${response.payload}');
    }
    final payload = response.payload;
    if (payload == null) return;
    try {
      final data = jsonDecode(payload) as Map<String, dynamic>;
      final type = data['type'];
      if (type is String) {
        ReminderTelemetry.logOpened(type);
        _logPushOpened(type);
      }
      _emitTap(
        NotificationTap(
          data: data,
          title: data[notificationPayloadTitleKey] as String? ?? '',
          body: data[notificationPayloadBodyKey] as String? ?? '',
        ),
      );
    } catch (e) {
      debugPrint('❌ Error parsing local notification payload: $e');
    }
  }

  /// A tapped push is a `notification_opened`. A local class reminder is not a
  /// push and keeps its own event.
  void _logPushOpened(String type) {
    if (ReminderTelemetry.isReminderType(type)) return;
    AppAnalytics.notificationOpened(type);
  }

  /// Handle a push tapped from the background or a closed app.
  void _handleNotificationTap(RemoteMessage message) {
    debugPrint('👆 Notification tapped');
    if (!kReleaseMode) debugPrint('👆 Data: ${message.data}');

    final type = message.data['type'];
    if (type is String && ReminderTelemetry.isReminderType(type)) {
      ReminderTelemetry.logOpened(type);
    }
    if (type is String) _logPushOpened(type);
    _emitTap(
      NotificationTap(
        data: message.data,
        title: message.notification?.title ?? '',
        body: message.notification?.body ?? '',
      ),
    );
  }

  /// Check if app was opened from terminated state via notification tap
  Future<void> _checkInitialMessage() async {
    try {
      final initialMessage = await _messaging.getInitialMessage();
      if (initialMessage != null) {
        debugPrint('🚀 App opened from terminated state via notification');
        if (!kReleaseMode) debugPrint('🚀 Data: ${initialMessage.data}');
        _handleNotificationTap(initialMessage);
      }
    } catch (e) {
      debugPrint('❌ Error checking initial message: $e');
    }
  }

  /// Subscribe to a topic (for group notifications)
  Future<void> subscribeToTopic(String topic) async {
    try {
      await _messaging.subscribeToTopic(topic);
      debugPrint('✅ Subscribed to topic: $topic');
    } catch (e) {
      debugPrint('❌ Error subscribing to topic $topic: $e');
    }
  }

  /// Unsubscribe from a topic
  Future<void> unsubscribeFromTopic(String topic) async {
    try {
      await _messaging.unsubscribeFromTopic(topic);
      debugPrint('✅ Unsubscribed from topic: $topic');
    } catch (e) {
      debugPrint('❌ Error unsubscribing from topic $topic: $e');
    }
  }

  /// The member is leaving: a push setup still under way registers nothing,
  /// and the next member gets their own. Call it before anything is awaited.
  void endSession() {
    _session++;
    _pushSetup = null;
  }

  /// Delete FCM token (call this on logout)
  Future<void> deleteToken() async {
    endSession();
    try {
      await _messaging.deleteToken();
      _currentToken = null;
      debugPrint('✅ FCM token deleted');
    } catch (e) {
      debugPrint('❌ Error deleting FCM token: $e');
    }
  }

  /// Dispose resources
  void dispose() {
    _notificationTapController.close();
  }
}
