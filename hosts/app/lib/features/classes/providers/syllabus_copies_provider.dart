import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/syllabus_copies.dart';
import '../repositories/syllabus_copies_repository.dart';

final syllabusCopiesRepositoryProvider = Provider<SyllabusCopiesRepository>(
  (ref) => SyllabusCopiesRepository(),
);

/// One class's hard copy requests, for its teacher.
final classCopiesProvider = FutureProvider.autoDispose.family<ClassCopies, int>(
  (ref, classId) => ref.read(syllabusCopiesRepositoryProvider).ofClass(classId),
  retry: (retryCount, error) => null,
);

/// The requests the member handles, by status (null: every status).
final copiesDeskProvider = FutureProvider.autoDispose
    .family<CopiesDesk, String?>(
      (ref, status) => ref.read(syllabusCopiesRepositoryProvider).desk(status),
      retry: (retryCount, error) => null,
    );
