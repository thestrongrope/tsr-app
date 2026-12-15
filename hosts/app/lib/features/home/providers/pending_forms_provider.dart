import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../classes/providers/classes_provider.dart';
import '../models/pending_class_forms.dart';
import '../repositories/pending_forms_repository.dart';

final pendingFormsRepositoryProvider = Provider<PendingFormsRepository>(
  (ref) => PendingFormsRepository(),
);

/// The classes Home reminds the member about. Asked only when the member has a
/// class they teach or are class admin of: anyone else has nothing to fill in,
/// and the server would answer an empty list. A failed call is an error state
/// the reminder shows as nothing; no automatic retry keeps it quiet.
final pendingFormsProvider =
    FutureProvider.autoDispose<List<PendingClassForms>>((ref) {
      final classes = ref.watch(classesProvider.select((s) => s.classes));
      if (classes == null || !classes.any((c) => c.isResponsible)) {
        return const <PendingClassForms>[];
      }
      return ref.watch(pendingFormsRepositoryProvider).getPendingForms();
    }, retry: (retryCount, error) => null);
