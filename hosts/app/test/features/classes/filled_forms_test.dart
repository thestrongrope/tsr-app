import 'dart:io';

import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:hive_ce/hive.dart';
import 'package:the_strong_rope/core/constants/app_constants.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/network/api_client.dart';
import 'package:the_strong_rope/core/providers/connectivity_provider.dart';
import 'package:the_strong_rope/core/providers/permissions_provider.dart';
import 'package:the_strong_rope/core/services/local_data_cleaner.dart';
import 'package:the_strong_rope/core/services/scheduled_notification_service.dart';
import 'package:the_strong_rope/core/utils/api_datetime.dart';
import 'package:the_strong_rope/features/classes/models/models.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:the_strong_rope/features/classes/providers/conduction_queue_provider.dart';
import 'package:the_strong_rope/features/classes/providers/filled_forms_provider.dart';
import 'package:the_strong_rope/features/classes/repositories/classes_repository.dart';
import 'package:the_strong_rope/features/classes/services/conduction_queue_store.dart';
import 'package:the_strong_rope/features/home/providers/recent_actions_provider.dart';
import 'package:timezone/data/latest_all.dart' as tzdata;
import 'package:timezone/timezone.dart' as tz;

const _classId = 10;
const _member = 100;

/// The pending notifications: whether each repeats.
class _Plugin implements FlutterLocalNotificationsPlugin {
  final pending = <int, bool>{};

  @override
  Future<List<PendingNotificationRequest>>
  pendingNotificationRequests() async => [
    for (final id in pending.keys) PendingNotificationRequest(id, '', '', ''),
  ];

  @override
  Future<void> cancel(int id, {String? tag}) async => pending.remove(id);

  @override
  T? resolvePlatformSpecificImplementation<
    T extends FlutterLocalNotificationsPlatform
  >() => null;

  @override
  dynamic noSuchMethod(Invocation invocation) {
    if (invocation.memberName == #zonedSchedule) {
      pending[invocation.positionalArguments[0] as int] =
          invocation.namedArguments[#matchDateTimeComponents] != null;
      return Future<void>.value();
    }
    return super.noSuchMethod(invocation);
  }
}

class _Repository extends ClassesRepository {
  _Repository(this.classes);

  final List<ClassModel> classes;
  ApiException? refusal;
  var listCalls = 0;

  @override
  Future<List<ClassModel>> getEnrolledClasses({bool allowSaved = true}) async {
    listCalls++;
    return classes;
  }

  @override
  Future<ConductionSession> addConduction(
    int classId,
    Map<String, dynamic> payload,
  ) async {
    if (refusal != null) throw refusal!;
    return ConductionSession(
      id: 1,
      conductedOn: DateTime.parse(payload['conductedOn'] as String),
      conducted: true,
    );
  }
}

class _Teacher extends PermissionsNotifier {
  _Teacher() {
    state = const PermissionsState(
      payload: PermissionsPayload(
        version: 4,
        permissions: ['sessions:create:own'],
        scopes: PermissionScopes(own: [_classId], taught: [_classId]),
        issuedAt: '',
      ),
    );
  }
}

class _Offline extends OfflineNotifier {
  _Offline(this.offline);

  final bool offline;

  @override
  bool build() => offline;
}

void main() {
  late Directory dir;
  late Box box;
  late _Plugin plugin;
  late ProviderContainer container;
  late _Repository repo;
  int? signedIn;

  // The class meets tomorrow, so its next day is the same whatever the time.
  late DateTime tomorrow;
  const weekly = 100000 + _classId * 1000 + 1;

  ClassModel cls({List<String> formDates = const []}) => ClassModel(
    id: _classId,
    code: 'SM2',
    name: 'Salman 2',
    level: 1,
    gender: 1,
    status: 'A',
    role: 'conducting',
    formDates: formDates,
    schedules: [
      ClassSchedule(
        day: tomorrow.weekday,
        hour: 19,
        minute: 0,
        timezone: 'Asia/Kolkata',
      ),
    ],
  );

  Future<void> settle() async {
    for (var i = 0; i < 20; i++) {
      await Future<void>.delayed(const Duration(milliseconds: 1));
    }
  }

  Future<void> start({
    bool offline = false,
    List<String> formDates = const [],
  }) async {
    repo = _Repository([cls(formDates: formDates)]);
    container = ProviderContainer(
      overrides: [
        recentActionsMemberProvider.overrideWithValue(_member),
        filledFormsOwnerProvider.overrideWithValue(() => signedIn),
        classesRepositoryProvider.overrideWithValue(repo),
        permissionsProvider.overrideWith((ref) => _Teacher()),
        conductionQueueStoreProvider.overrideWithValue(
          ConductionQueueStore(box),
        ),
        isOfflineProvider.overrideWith(() => _Offline(offline)),
      ],
    );
    await container.read(classesProvider.notifier).loadClasses();
    await settle();
  }

  /// The weekly conduction reminder, or the four that stand in for it.
  List<bool> repeats() => [
    for (final e in plugin.pending.entries)
      if (e.key % 10 != 0) e.value,
  ];

  void expectFilled() {
    expect(plugin.pending.keys, isNot(contains(weekly)));
    expect(repeats(), [false, false, false, false]);
  }

  void expectNotFilled() {
    expect(plugin.pending.keys, contains(weekly));
    expect(repeats(), [true]);
  }

  Map<String, dynamic> payload() => {
    'conductedOn': isoDay(tomorrow),
    'recordedAt': '2026-10-20T08:30:00.000Z',
  };

  ConductionQueueNotifier queue() =>
      container.read(conductionQueueProvider.notifier);

  setUpAll(tzdata.initializeTimeZones);

  setUp(() async {
    final now = tz.TZDateTime.now(tz.getLocation('Asia/Kolkata'));
    tomorrow = DateTime(now.year, now.month, now.day + 1);
    dir = await Directory.systemTemp.createTemp('hive_filled_forms');
    Hive.init(dir.path);
    box = await Hive.openBox(AppConstants.settingsBoxKey);
    plugin = _Plugin();
    signedIn = _member;
    await ScheduledNotificationService.instance.initialize(plugin);
  });

  tearDown(() async {
    container.dispose();
    await Hive.close();
    await dir.delete(recursive: true);
  });

  test('TC-PCF-R5-03 a saved form reschedules at once, with no call', () async {
    await start();
    expectNotFilled();

    await container
        .read(filledFormsProvider.notifier)
        .add(_classId, isoDay(tomorrow));
    await settle();

    expectFilled();
    expect(repo.listCalls, 1);
  });

  test(
    'a queued form counts, and after a restart offline still does',
    () async {
      await start(offline: true);

      await queue().enqueue(_classId, payload());
      await settle();
      expectFilled();

      container.dispose();
      plugin.pending.clear();
      await start(offline: true);
      expectFilled();
    },
  );

  test('a form the server refuses is not filled', () async {
    await start(offline: true);
    await queue().enqueue(_classId, payload());
    repo.refusal = const ApiException('Class is closed', 422);

    await queue().replay();
    await settle();

    expectNotFilled();
  });

  test('a discarded form is not filled', () async {
    await start(offline: true);
    await queue().enqueue(_classId, payload());
    await settle();

    await queue().discard('$_classId:${isoDay(tomorrow)}');
    await settle();

    expectNotFilled();
  });

  test('a refused form sent again is filled once more', () async {
    await start(offline: true);
    await queue().enqueue(_classId, payload());
    repo.refusal = const ApiException('Class is closed', 422);
    await queue().replay();
    repo.refusal = null;

    await queue().retry('$_classId:${isoDay(tomorrow)}');
    await settle();

    expectFilled();
  });

  test('the days the server says are filled count too', () async {
    await start(formDates: [isoDay(tomorrow)]);

    expectFilled();
  });

  test('days before yesterday are dropped', () async {
    await box.put('filled_forms:$_member', [
      '$_classId|2020-01-01',
      '$_classId|${isoDay(tomorrow)}',
    ]);
    await start();

    expect(container.read(filledFormsProvider), {
      '$_classId|${isoDay(tomorrow)}',
    });
  });

  test('sign-out empties the set and re-arms nothing', () async {
    await start();
    await container
        .read(filledFormsProvider.notifier)
        .add(_classId, isoDay(tomorrow));
    await settle();

    await FilledFormsStore().clearAll();
    signedIn = null;
    container.read(classesProvider.notifier).clear();
    await settle();

    expect(container.read(filledFormsProvider), isEmpty);
    expect(plugin.pending, isEmpty);
  });

  test('clearing the device removes the set', () async {
    await box.put('filled_forms:$_member', ['$_classId|2026-12-24']);
    await start();

    await clearPerUserLocalData();

    expect(box.get('filled_forms:$_member'), isNull);
  });
}
