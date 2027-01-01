import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:hive_ce/hive.dart';

import '../../core/constants/app_constants.dart';
import '../../core/network/api_client.dart';
import '../../core/services/saved_copy.dart';
import '../classes/models/class_model.dart';
import '../classes/repositories/classes_repository.dart';
import '../meetings/models/meeting.dart';
import '../meetings/repositories/meetings_repository.dart';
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
    Future<List<Json>> Function(DateTime from, DateTime to)? fetchMeetings,
    DateTime Function()? clock,
    bool Function()? isCurrentOwner,
  }) : _box = box ?? Hive.box<dynamic>(AppConstants.cacheBoxKey),
       _fetch =
           fetch ?? (() => ApiClient().get<Map<String, Object?>>('/calendar')),
       _fetchClasses =
           fetchClasses ??
           (() => ClassesRepository().getEnrolledClasses(allowSaved: false)),
       _fetchMeetings =
           fetchMeetings ??
           ((from, to) => MeetingsRepository().between(from, to)),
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
  final Future<List<Json>> Function(DateTime, DateTime) _fetchMeetings;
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
    final meetings = await _meetings(fetchedAt);
    final fresh = EventCalendar.fromAnswer(
      answer,
      fetchedAt: fetchedAt,
      classes: classes,
      meetings: [for (final json in meetings) MeetingSummary.fromJson(json)],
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
        'meetings': meetings,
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

  /// The meetings the member is invited to, as sent. A failure of this call
  /// alone leaves the calendar working, with the meetings saved last.
  Future<List<Json>> _meetings(DateTime fetchedAt) async {
    final (from, to) = meetingDays(fetchedAt);
    try {
      return [
        for (final meeting in await _fetchMeetings(from, to))
          if (MeetingSummary.fromJson(meeting).invited) meeting,
      ];
    } on ApiException catch (e) {
      // An older server has no meetings, and some accounts may have none.
      if (e.statusCode == 404 || e.statusCode == 403) return const [];
      debugPrint('🟡 Failed to fetch the meetings: $e');
    } catch (e) {
      debugPrint('🟡 Failed to fetch the meetings: $e');
    }
    return _savedMeetings();
  }

  List<Json> _savedMeetings() {
    final saved = _copies.read(_key);
    if (saved is! String) return const [];
    final meetings = (jsonDecode(saved) as Map)['meetings'] as List?;
    return [for (final meeting in meetings ?? const []) meeting as Json];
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
