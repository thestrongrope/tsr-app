import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:hive_ce/hive.dart';

import '../../core/constants/app_constants.dart';
import '../../core/network/api_client.dart';
import '../../core/services/saved_copy.dart';
import '../classes/models/class_model.dart';
import '../classes/repositories/classes_repository.dart';
import 'class_times.dart';
import 'event_calendar_models.dart';

/// The offered calendars, their events and the member's class times, with one
/// saved copy per member in `cache_box` under `event_calendar:<token>`.
class EventCalendarRepository {
  EventCalendarRepository({
    required this.owner,
    Box<dynamic>? box,
    Future<Map<String, Object?>> Function()? fetch,
    Future<List<ClassModel>> Function()? fetchClasses,
    DateTime Function()? clock,
    bool Function()? isCurrentOwner,
  }) : _box = box ?? Hive.box<dynamic>(AppConstants.cacheBoxKey),
       _fetch =
           fetch ?? (() => ApiClient().get<Map<String, Object?>>('/calendar')),
       _fetchClasses =
           fetchClasses ??
           (() => ClassesRepository().getEnrolledClasses(allowSaved: false)),
       _clock = clock ?? DateTime.now,
       _isCurrentOwner = isCurrentOwner ?? (() => signedInToken() == owner);

  static const _prefix = 'event_calendar:';

  /// Counts [clearAll]. Sign-out wipes the copies before it forgets who was
  /// signed in, so the owner alone does not stop a late answer being saved.
  static int _wipes = 0;

  final int owner;
  final Box<dynamic> _box;
  final Future<Map<String, Object?>> Function() _fetch;
  final Future<List<ClassModel>> Function() _fetchClasses;
  final DateTime Function() _clock;
  final bool Function() _isCurrentOwner;

  String get _key => '$_prefix$owner';

  SavedCopies get _copies => SavedCopies(
    _box,
    owner: () => _isCurrentOwner() ? owner : null,
    clock: _clock,
    maxAge: null,
  );

  /// The last saved copy, however old; null when there is none to read.
  EventCalendar? read() {
    final saved = _copies.read(_key);
    if (saved is! String) return null;
    try {
      return EventCalendar.fromSaved(
        Map<String, Object?>.from(jsonDecode(saved) as Map),
      );
    } catch (e) {
      debugPrint('🟡 Failed to read the saved event calendar: $e');
      return null;
    }
  }

  /// Fetches both and saves them together, so there is one honest time of last
  /// update. Throws, leaving the saved copy, when either fails.
  Future<EventCalendar> refresh() async {
    final wipes = _wipes;
    final answer = await _fetch();
    final classes = await _classes();
    final fetchedAt = _clock().toUtc();
    final fresh = EventCalendar.fromAnswer(
      answer,
      fetchedAt: fetchedAt,
      classes: classes,
    );
    if (wipes != _wipes || !_isCurrentOwner()) {
      throw StateError('Calendar member changed');
    }
    await _copies.save(
      _key,
      jsonEncode({
        'fetchedAt': fetchedAt.toIso8601String(),
        'answer': answer,
        'classes': [for (final cls in classes) cls.toJson()],
      }),
    );
    return fresh;
  }

  Future<List<ShownClass>> _classes() async {
    try {
      return shownClasses(await _fetchClasses());
    } on ApiException catch (e) {
      // This member may not list classes, so has none to show.
      if (e.statusCode == 403) return const [];
      rethrow;
    }
  }

  /// Removes every member's saved copy.
  static Future<void> clearAll() async {
    _wipes++;
    final box = Hive.box<dynamic>(AppConstants.cacheBoxKey);
    await box.deleteAll(
      box.keys.where((key) => '$key'.startsWith(_prefix)).toList(),
    );
  }
}
