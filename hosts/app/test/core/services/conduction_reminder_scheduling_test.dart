import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/core/permissions/capabilities.dart';
import 'package:the_strong_rope/core/models/permissions_payload.dart';
import 'package:the_strong_rope/core/services/scheduled_notification_service.dart';
import 'package:the_strong_rope/features/classes/models/class_model.dart';
import 'package:the_strong_rope/features/classes/models/class_schedule.dart';
import 'package:the_strong_rope/features/classes/providers/classes_provider.dart';
import 'package:timezone/data/latest_all.dart' as tzdata;
import 'package:timezone/timezone.dart' as tz;

/// Records what `rescheduleAll` asks the platform plugin to schedule, and
/// keeps what is pending. Every call yields, so overlapping runs interleave.
class _RecordingPlugin implements FlutterLocalNotificationsPlugin {
  final scheduledIds = <int>[];
  final scheduledTexts = <String>[];
  final pending = <int, ({tz.TZDateTime at, DateTimeComponents? repeat})>{};

  @override
  Future<List<PendingNotificationRequest>> pendingNotificationRequests() async {
    await Future<void>.delayed(Duration.zero);
    return [
      for (final id in pending.keys)
        PendingNotificationRequest(id, null, null, null),
    ];
  }

  @override
  Future<void> cancel(int id, {String? tag}) async {
    await Future<void>.delayed(Duration.zero);
    pending.remove(id);
  }

  @override
  T? resolvePlatformSpecificImplementation<
    T extends FlutterLocalNotificationsPlatform
  >() => null;

  @override
  dynamic noSuchMethod(Invocation invocation) {
    if (invocation.memberName == #zonedSchedule) {
      final id = invocation.positionalArguments[0] as int;
      scheduledIds.add(id);
      scheduledTexts
        ..add(invocation.positionalArguments[1] as String)
        ..add(invocation.positionalArguments[2] as String);
      pending[id] = (
        at: invocation.positionalArguments[3] as tz.TZDateTime,
        repeat:
            invocation.namedArguments[#matchDateTimeComponents]
                as DateTimeComponents?,
      );
      return Future<void>.delayed(Duration.zero);
    }
    return super.noSuchMethod(invocation);
  }
}

// Mirrors the service's id layout: 100000 + classId * 1000 + index * 10 + type.
int _classReminderId(int classId) => 100000 + classId * 1000;
int _conductionReminderId(int classId) => 100000 + classId * 1000 + 1;

ClassModel _class(
  int id, {
  int gender = 1,
  String? role,
  String? code,
  String? name,
}) => ClassModel(
  id: id,
  code: code ?? 'C$id',
  name: name ?? 'Class $id',
  level: 1,
  gender: gender,
  status: 'A',
  role: role,
  schedules: const [
    ClassSchedule(day: 3, hour: 19, minute: 0, timezone: 'Asia/Kolkata'),
  ],
);

PermissionsPayload _held(
  List<String> permissions, {
  PermissionScopes scopes = const PermissionScopes(),
}) => PermissionsPayload(
  version: 4,
  permissions: permissions,
  scopes: scopes,
  issuedAt: '',
);

Capabilities _capabilities(PermissionsPayload? permissions) =>
    Capabilities.of(payload: permissions, classes: null);

void main() {
  late _RecordingPlugin plugin;

  setUpAll(tzdata.initializeTimeZones);

  setUp(() async {
    plugin = _RecordingPlugin();
    await ScheduledNotificationService.instance.initialize(plugin);
  });

  /// Runs rescheduleAll the way ClassesNotifier does, with both reminders on.
  Future<List<int>> schedule(
    PermissionsPayload? permissions,
    List<ClassModel> classes,
  ) async {
    await ScheduledNotificationService.instance.rescheduleAll(
      classes: classes,
      classReminderEnabled: true,
      conductionReminderEnabled: true,
      remindsConduction: (cls) =>
          remindsConductionFor(_capabilities(permissions), cls),
      formFilled: (_, _) => false,
    );
    return plugin.scheduledIds;
  }

  test(
    'a student gets the class reminder and no conduction reminder',
    () async {
      final ids = await schedule(
        _held([
          'classes:read:enrolled',
        ], scopes: const PermissionScopes(enrolled: [10])),
        [_class(10, role: 'attending')],
      );
      expect(ids, [_classReminderId(10)]);
    },
  );

  test('reminders name the class by its code, not its full name', () async {
    await schedule(
      _held([
        'sessions:create:own',
      ], scopes: const PermissionScopes(own: [10], taught: [10])),
      [_class(10, role: 'conducting', code: 'SM2', name: 'SALMAN2')],
    );
    expect(plugin.scheduledTexts, isNotEmpty);
    expect(plugin.scheduledTexts.where((t) => t.contains('SM2')), hasLength(4));
    expect(plugin.scheduledTexts.where((t) => t.contains('SALMAN2')), isEmpty);
  });

  test('no permissions yet: no conduction reminder', () async {
    final ids = await schedule(null, [_class(10, role: 'conducting')]);
    expect(ids, [_classReminderId(10)]);
  });

  test('the class teacher gets a conduction reminder', () async {
    final ids = await schedule(
      _held([
        'sessions:create:own',
      ], scopes: const PermissionScopes(own: [10], taught: [10])),
      [_class(10, role: 'conducting')],
    );
    expect(ids, containsAll([_classReminderId(10), _conductionReminderId(10)]));
    expect(ids.length, 2);
  });

  test(
    'rescheduleAll reports how many of each reminder it scheduled',
    () async {
      final permissions = _held([
        'sessions:create:own',
      ], scopes: const PermissionScopes(own: [10], taught: [10]));
      final counts = await ScheduledNotificationService.instance.rescheduleAll(
        classes: [
          _class(10, role: 'conducting'),
          _class(11, role: 'attending'),
        ],
        classReminderEnabled: true,
        conductionReminderEnabled: true,
        remindsConduction: (cls) =>
            remindsConductionFor(_capabilities(permissions), cls),
        formFilled: (_, _) => false,
      );
      expect(counts.classReminders, 2);
      expect(counts.conductionReminders, 1);
    },
  );

  test('a teacher gets none for a class they only attend', () async {
    final ids = await schedule(
      _held([
        'sessions:create:own',
      ], scopes: const PermissionScopes(own: [10], taught: [10])),
      [_class(10, role: 'conducting'), _class(11, role: 'attending')],
    );
    expect(ids, contains(_conductionReminderId(10)));
    expect(ids, isNot(contains(_conductionReminderId(11))));
  });

  test('an MCQ admin gets the tile permission but no reminder', () async {
    final permissions = _held([
      'sessions:create:own',
      'mcqs:manage:own',
    ], scopes: const PermissionScopes(own: [10], taught: []));
    final cls = _class(10, role: 'attending');
    expect(
      permissions.can('sessions:create', classId: 10, classGender: 1),
      isTrue,
    );

    final ids = await schedule(permissions, [cls]);
    expect(ids, [_classReminderId(10)]);
  });

  test(
    'a coordinator gets no conduction reminders for managed classes',
    () async {
      final ids = await schedule(
        _held([
          'sessions:create:assigned',
        ], scopes: const PermissionScopes(assigned: [10])),
        [_class(10, role: 'managing'), _class(11, role: 'managing')],
      );
      expect(ids, isNot(contains(_conductionReminderId(10))));
      expect(ids, isNot(contains(_conductionReminderId(11))));
    },
  );

  test(
    'a gender admin gets no conduction reminders for managed classes',
    () async {
      final ids = await schedule(
        _held([
          'sessions:create:gender',
        ], scopes: const PermissionScopes(gender: 2)),
        [
          _class(20, gender: 2, role: 'managing'),
          _class(10, gender: 1, role: 'managing'),
        ],
      );
      expect(ids, isNot(contains(_conductionReminderId(20))));
      expect(ids, isNot(contains(_conductionReminderId(10))));
    },
  );

  test('a super admin attending a class gets no conduction reminder', () async {
    final ids = await schedule(_held(['sessions:create:all']), [
      _class(10, role: 'attending'),
    ]);
    expect(ids, [_classReminderId(10)]);
  });

  test('a managed class gets no class-start reminder', () async {
    final ids = await schedule(
      _held([
        'sessions:create:assigned',
        'sessions:create:all',
      ], scopes: const PermissionScopes(assigned: [10])),
      [
        _class(10, role: 'managing'),
        _class(11, role: 'managing'),
        _class(12, role: 'attending'),
      ],
    );
    expect(ids, isNot(contains(_classReminderId(10))));
    expect(ids, isNot(contains(_classReminderId(11))));
    expect(ids, contains(_classReminderId(12)));
    // Managing a class brings no conduction reminder either.
    expect(ids, isNot(contains(_conductionReminderId(10))));
    expect(ids, isNot(contains(_conductionReminderId(11))));
  });

  test('conduction reminders off: none, even for the teacher', () async {
    await ScheduledNotificationService.instance.rescheduleAll(
      classes: [_class(10, role: 'conducting')],
      classReminderEnabled: true,
      conductionReminderEnabled: false,
      remindsConduction: (_) => true,
      formFilled: (_, _) => false,
    );
    expect(plugin.scheduledIds, [_classReminderId(10)]);
  });

  group('a filled form (PCF-R5)', () {
    const zone = 'Asia/Kolkata';

    ClassModel cls({
      int day = 3,
      int hour = 19,
      int minute = 0,
      String timezone = zone,
    }) => _class(10, role: 'conducting').copyWith(
      schedules: [
        ClassSchedule(day: day, hour: hour, minute: minute, timezone: timezone),
      ],
    );

    tz.TZDateTime at(int y, int m, int d, int h, int min, [String? name]) =>
        tz.TZDateTime(tz.getLocation(name ?? zone), y, m, d, h, min);

    final weekly = _conductionReminderId(10);

    Future<({int classReminders, int conductionReminders})> run(
      ClassModel c,
      tz.TZDateTime clock,
      Set<String> filled,
    ) => ScheduledNotificationService.instance.rescheduleAll(
      classes: [c],
      classReminderEnabled: false,
      conductionReminderEnabled: true,
      remindsConduction: (_) => true,
      formFilled: (_, day) =>
          filled.contains(day.toIso8601String().substring(0, 10)),
      clock: clock,
    );

    List<tz.TZDateTime> due() =>
        [for (final p in plugin.pending.values) p.at]..sort();

    // Wednesday 23 Dec 2026, before the class.
    test(
      'TC-PCF-R5-01 none today, one in each of the next four weeks',
      () async {
        final counts = await run(cls(), at(2026, 12, 23, 12, 0), {
          '2026-12-23',
        });

        expect(due(), [
          at(2026, 12, 30, 19, 45),
          at(2027, 1, 6, 19, 45),
          at(2027, 1, 13, 19, 45),
          at(2027, 1, 20, 19, 45),
        ]);
        expect(
          plugin.pending.values.map((p) => p.repeat),
          everyElement(isNull),
        );
        expect(plugin.pending.keys, isNot(contains(weekly)));
        expect(counts.conductionReminders, 1);
      },
    );

    test('TC-PCF-R5-02 not filled: the weekly one, as before', () async {
      await run(cls(), at(2026, 12, 23, 12, 0), {'2026-12-16'});

      expect(plugin.pending.keys, [weekly]);
      expect(plugin.pending[weekly]!.at, at(2026, 12, 23, 19, 45));
      expect(
        plugin.pending[weekly]!.repeat,
        DateTimeComponents.dayOfWeekAndTime,
      );
    });

    test(
      'the class day is the schedule\'s day, not the day it fires',
      () async {
        // Wednesday 23:30 notifies on Thursday at 00:15.
        await run(cls(hour: 23, minute: 30), at(2026, 12, 24, 0, 0), {
          '2026-12-23',
        });

        expect(due().first, at(2026, 12, 31, 0, 15));
        expect(due(), hasLength(4));
      },
    );

    test('a later week already filled gets none', () async {
      await run(cls(), at(2026, 12, 23, 12, 0), {'2026-12-23', '2026-12-30'});

      expect(due().first, at(2027, 1, 6, 19, 45));
      expect(due(), hasLength(3));
    });

    test('the four keep the local time over a clock change', () async {
      const chicago = 'America/Chicago';
      await run(cls(timezone: chicago), at(2026, 10, 28, 12, 0, chicago), {
        '2026-10-28',
      });

      expect(due().first, at(2026, 11, 4, 19, 45, chicago));
    });

    test(
      'overlapping reschedules leave only the last one\'s reminders',
      () async {
        final clock = at(2026, 12, 23, 12, 0);
        await Future.wait([
          run(cls(), clock, const {}),
          run(cls(), clock, {'2026-12-23'}),
        ]);

        expect(plugin.pending.keys, isNot(contains(weekly)));
        expect(plugin.pending, hasLength(4));
      },
    );

    test('a class reschedule restores the weekly one', () async {
      final clock = at(2026, 12, 23, 12, 0);
      await run(cls(), clock, {'2026-12-23'});
      await run(cls(), clock, const {});

      expect(plugin.pending.keys, [weekly]);
    });
  });
}
