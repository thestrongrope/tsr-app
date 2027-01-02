import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../admin/providers/standard_mcqs_provider.dart';
import '../../classes/providers/classes_provider.dart';
import '../models/pending_mcq.dart';
import '../repositories/pending_forms_repository.dart';

final pendingFormsRepositoryProvider = Provider<PendingFormsRepository>(
  (ref) => PendingFormsRepository(),
);

/// The forms and MCQs Home reminds the member about. Asked only when the member has a
/// class they teach or are class admin of: anyone else has nothing to fill in,
/// and the server would answer an empty list. A failed call is an error state
/// the reminder shows as nothing; no automatic retry keeps it quiet.
final pendingFormsProvider = FutureProvider.autoDispose<PendingReminders>((
  ref,
) {
  final classes = ref.watch(classesProvider.select((s) => s.classes));
  if (classes == null || !classes.any((c) => c.isResponsible)) {
    return PendingReminders.none;
  }
  return ref.watch(pendingFormsRepositoryProvider).getPending();
}, retry: (retryCount, error) => null);

/// How many MCQ translations wait for the member to check. Asked only of a
/// reviewer; Home shows a failed call as nothing.
final mcqsToCheckProvider = FutureProvider.autoDispose<int>((ref) async {
  final reviewer = ref.watch(
    capabilitiesProvider.select((c) => c.canReviewStandardMcqs),
  );
  if (!reviewer) return 0;
  return (await ref.watch(myMcqReviewsProvider.future)).toCheck;
}, retry: (retryCount, error) => null);
