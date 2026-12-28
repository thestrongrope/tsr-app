import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/report_draft.dart';
import '../models/saved_report.dart';
import '../repositories/saved_reports_repository.dart';

final savedReportsRepositoryProvider = Provider<SavedReportsRepository>(
  (ref) => SavedReportsRepository(),
);

/// What the form offers.
final reportFiguresProvider = FutureProvider.autoDispose<ReportFigures>(
  (ref) => ref.watch(savedReportsRepositoryProvider).figures(),
  retry: (retryCount, error) => null,
);

/// What a change or a copy of the report starts from.
final reportDraftProvider = FutureProvider.autoDispose
    .family<ReportDraft, String>(
      (ref, key) => ref.watch(savedReportsRepositoryProvider).definition(key),
      retry: (retryCount, error) => null,
    );

/// The genders, levels, countries and cities there are to choose from, for a
/// gender (null for the reader's own). They come with every report, so this
/// asks for the smallest one.
final reportChoicesProvider = FutureProvider.autoDispose
    .family<SavedFilters, int?>((ref, gender) async {
      final report = await ref.watch(savedReportsRepositoryProvider).preview({
        'columns': ['class'],
        'gender': gender,
      });
      return report.filters;
    }, retry: (retryCount, error) => null);
