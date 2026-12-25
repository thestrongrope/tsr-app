import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/providers/connectivity_provider.dart';
import '../../core/providers/permissions_provider.dart';
import '../home/providers/recent_actions_provider.dart';
import 'calendar_choices_store.dart';
import 'event_calendar_models.dart';
import 'event_calendar_repository.dart';

final eventCalendarRepositoryFactoryProvider =
    Provider<EventCalendarRepository Function(int)>(
      (ref) =>
          (owner) => EventCalendarRepository(owner: owner),
    );
final eventCalendarClockProvider = Provider<DateTime Function()>(
  (ref) => DateTime.now,
);

/// The calendar on Home and on its own screen; null for a guest. It lives
/// while either does. Opening the screen fetches
/// ([EventCalendarNotifier.opened]); pull-down calls
/// [EventCalendarNotifier.refresh].
final eventCalendarProvider =
    NotifierProvider.autoDispose<
      EventCalendarNotifier,
      AsyncValue<EventCalendar?>
    >(EventCalendarNotifier.new);

class EventCalendarNotifier extends Notifier<AsyncValue<EventCalendar?>> {
  static const _resumeAfter = Duration(hours: 1);

  EventCalendarRepository? _repository;
  DateTime? _lastRefresh;
  bool _started = false;
  bool _refreshing = false;
  bool _refreshQueued = false;
  int _generation = 0;

  @override
  AsyncValue<EventCalendar?> build() {
    final owner = ref.watch(recentActionsMemberProvider);
    final generation = ++_generation;
    final repository = owner == null
        ? null
        : ref.read(eventCalendarRepositoryFactoryProvider)(owner);
    _repository = repository;
    _lastRefresh = null;
    _started = false;
    _refreshing = false;
    _refreshQueued = false;
    ref.onDispose(() => _generation++);
    ref.listen(isOfflineProvider, (_, offline) {
      if (!offline) refresh();
    });
    final resumes = PermissionsNotifier.resumeEvents.stream.listen(
      (_) => _resume(),
    );
    ref.onDispose(resumes.cancel);
    if (repository == null) return const AsyncData(null);
    Future.microtask(() async {
      if (generation != _generation) return;
      _started = true;
      final saved = repository.read();
      if (saved != null) state = AsyncData(saved);
      await refresh();
    });
    return const AsyncLoading();
  }

  Future<void> _resume() async {
    final last = _lastRefresh;
    final now = ref.read(eventCalendarClockProvider)();
    if (last == null || now.difference(last) >= _resumeAfter) await refresh();
  }

  /// The calendar's screen opened: fetches, unless the first load is still to
  /// start or a fetch is running.
  void opened() {
    if (!_started || _refreshing) return;
    // An error Home met earlier is not this screen's answer yet.
    if (state.hasError) state = const AsyncLoading();
    refresh();
  }

  /// A call made while a fetch is running fetches once more after it.
  Future<void> refresh() async {
    final repository = _repository;
    if (repository == null) return;
    if (_refreshing) {
      _refreshQueued = true;
      return;
    }
    _refreshing = true;
    final generation = _generation;
    try {
      final calendar = await repository.refresh();
      if (generation != _generation) return;
      state = AsyncData(calendar);
      _lastRefresh = ref.read(eventCalendarClockProvider)();
    } catch (error, stack) {
      if (generation != _generation) return;
      debugPrint('🟡 Failed to refresh the event calendar: $error');
      // The saved copy stays on screen, with its own date.
      final saved = repository.read();
      state = saved == null ? AsyncError(error, stack) : AsyncData(saved);
    }
    _refreshing = false;
    if (_refreshQueued) {
      _refreshQueued = false;
      await refresh();
    }
  }
}

final calendarChoicesStoreFactoryProvider =
    Provider<CalendarChoicesStore Function(int)>(
      (ref) => CalendarChoicesStore.new,
    );

/// The signed-in member's saved choices, null when they never chose. What
/// applies is `resolveChoices(calendar.calendars, choices)`.
final calendarChoicesProvider =
    NotifierProvider<CalendarChoicesNotifier, CalendarChoices?>(
      CalendarChoicesNotifier.new,
    );

class CalendarChoicesNotifier extends Notifier<CalendarChoices?> {
  CalendarChoicesStore? _store;

  @override
  CalendarChoices? build() {
    final owner = ref.watch(recentActionsMemberProvider);
    _store = owner == null
        ? null
        : ref.read(calendarChoicesStoreFactoryProvider)(owner);
    return _store?.read();
  }

  Future<void> follow(
    List<OfferedCalendar> calendars,
    String id, {
    required bool on,
  }) => _change((saved) => withFollowed(calendars, saved, id, on: on));

  Future<void> makeMain(List<OfferedCalendar> calendars, String id) =>
      _change((saved) => withMain(calendars, saved, id));

  Future<void> shiftMonth(List<OfferedCalendar> calendars, MonthShift shift) =>
      _change((saved) => withShift(calendars, saved, shift));

  /// The new choices apply before the write ends, so a second change builds on
  /// the first. A failed write puts the old ones back and throws.
  Future<void> _change(
    CalendarChoices Function(CalendarChoices? saved) edit,
  ) async {
    final store = _store;
    if (store == null) return;
    final previous = state;
    final next = edit(previous);
    state = next;
    try {
      await store.save(next);
    } catch (_) {
      if (identical(state, next)) state = previous;
      rethrow;
    }
  }
}
