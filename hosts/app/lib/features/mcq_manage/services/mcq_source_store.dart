import 'package:flutter/foundation.dart';
import 'package:hive_ce/hive.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/services/app_analytics.dart';

/// Remembers where an unpublished MCQ came from, on this device, from the
/// moment it is made until it is published.
///
/// It exists only for the `source` of the `mcq_published` analytics event: the
/// server does not record whether a teacher wrote an MCQ or copied it. Nothing
/// else may depend on it, and every failure here answers "unknown" or does
/// nothing, so it can never get in the way of making or publishing an MCQ.
class McqSourceStore {
  McqSourceStore([this._box]);

  final Box? _box;

  static String _key(int quizId) => 'mcqSource.$quizId';

  /// Records [source] for [quizId] and returns [quizId].
  int remember(int quizId, McqSource source) {
    try {
      (_box ?? Hive.box(AppConstants.settingsBoxKey)).put(
        _key(quizId),
        source.name,
      );
    } catch (e) {
      debugPrint('MCQ source not remembered: $e');
    }
    return quizId;
  }

  /// The source recorded for [quizId], which is then forgotten.
  McqSource take(int quizId) {
    try {
      final box = _box ?? Hive.box(AppConstants.settingsBoxKey);
      final name = box.get(_key(quizId));
      if (name == null) return McqSource.unknown;
      box.delete(_key(quizId));
      return McqSource.values.firstWhere(
        (s) => s.name == name,
        orElse: () => McqSource.unknown,
      );
    } catch (e) {
      debugPrint('MCQ source not read: $e');
      return McqSource.unknown;
    }
  }
}
