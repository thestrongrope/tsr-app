import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/competition.dart';
import '../repositories/competition_repository.dart';

/// The repository, as a provider so a test can stand in for the network.
final competitionRepositoryProvider = Provider<CompetitionRepository>(
  (ref) => CompetitionRepository(),
);

/// The newest quizzes, as many pages as asked for. Invalidate after a change.
final competitionListProvider = FutureProvider.autoDispose
    .family<CompetitionPage, int>((ref, pages) async {
      final repository = ref.watch(competitionRepositoryProvider);
      final items = <CompetitionSummary>[];
      var hasNext = true;
      for (var page = 1; page <= pages && hasNext; page++) {
        final read = await repository.list(page);
        items.addAll(read.items);
        hasNext = read.hasNext;
      }
      return CompetitionPage(items: items, hasNext: hasNext);
    }, retry: (retryCount, error) => null);
