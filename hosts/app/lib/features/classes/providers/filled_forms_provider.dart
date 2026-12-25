import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:hive_ce/hive.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/services/saved_copy.dart';
import '../../../core/utils/api_datetime.dart';

/// How a filled class form is remembered: the class and its day.
String filledFormKey(int classId, String day) => '$classId|$day';

/// Keeps the class days whose form each member filled or queued on this device,
/// in the settings box under `filled_forms:<token>`. [clearAll] removes every
/// member's on sign-out. A failure is logged, never thrown: a saved form must
/// not read as failed because of it.
class FilledFormsStore {
  FilledFormsStore([Box? box]) : _box = box;

  static const _prefix = 'filled_forms:';

  final Box? _box;

  Box get _settings => _box ?? Hive.box(AppConstants.settingsBoxKey);

  Set<String> read(int token) {
    try {
      final stored = _settings.get('$_prefix$token');
      return stored is List ? {for (final key in stored) '$key'} : {};
    } catch (e) {
      debugPrint('🟡 Failed to read the filled forms: $e');
      return {};
    }
  }

  Future<void> write(int token, Set<String> keys) async {
    try {
      await _settings.put('$_prefix$token', keys.toList());
    } catch (e) {
      debugPrint('🟡 Failed to save the filled forms: $e');
    }
  }

  Future<void> clearAll() async {
    final box = _settings;
    final keys = box.keys.where((k) => '$k'.startsWith(_prefix)).toList();
    await box.deleteAll(keys);
  }
}

final filledFormsStoreProvider = Provider<FilledFormsStore>(
  (ref) => FilledFormsStore(),
);

/// Says who is signed in, from the stored profile. Not the auth provider: the
/// class list depends on this set, and sign-out reads the class list from auth,
/// which would be a circle.
final filledFormsOwnerProvider = Provider<int? Function()>(
  (ref) => signedInToken,
);

/// What the phone knows of the signed-in member's filled class forms, from
/// yesterday on, as [filledFormKey]s. The after-class reminder of such a day is
/// not shown (PCF-R5).
final filledFormsProvider = NotifierProvider<FilledFormsNotifier, Set<String>>(
  FilledFormsNotifier.new,
);

class FilledFormsNotifier extends Notifier<Set<String>> {
  int? get _token => ref.read(filledFormsOwnerProvider)();

  @override
  Set<String> build() {
    final token = _token;
    if (token == null) return const {};
    return _recent(ref.read(filledFormsStoreProvider).read(token));
  }

  /// [day] is `YYYY-MM-DD`. Does nothing for a guest.
  Future<void> add(int classId, String day) =>
      _keep({...state, filledFormKey(classId, day)});

  Future<void> remove(int classId, String day) =>
      _keep({...state}..remove(filledFormKey(classId, day)));

  Future<void> _keep(Set<String> keys) async {
    final token = _token;
    final kept = _recent(keys);
    if (token == null || setEquals(kept, state)) return;
    state = kept;
    await ref.read(filledFormsStoreProvider).write(token, kept);
  }

  Set<String> _recent(Set<String> keys) {
    final now = DateTime.now();
    final yesterday = isoDay(DateTime(now.year, now.month, now.day - 1));
    return {
      for (final key in keys)
        if (key.split('|').last.compareTo(yesterday) >= 0) key,
    };
  }
}
