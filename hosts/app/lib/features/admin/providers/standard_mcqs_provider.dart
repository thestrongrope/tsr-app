import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/standard_mcqs.dart';
import '../repositories/standard_mcqs_repository.dart';

/// The repository, as a provider so a test can stand in for the network.
final standardMcqsRepositoryProvider = Provider<StandardMcqsRepository>(
  (ref) => StandardMcqsRepository(),
);

final mcqPageProvider = FutureProvider.autoDispose.family<McqPage, McqFilter>(
  (ref, filter) => ref.watch(standardMcqsRepositoryProvider).list(filter),
  retry: (retryCount, error) => null,
);

final mcqSetProvider = FutureProvider.autoDispose.family<McqSet, int>(
  (ref, id) => ref.watch(standardMcqsRepositoryProvider).get(id),
  retry: (retryCount, error) => null,
);

final mcqReviewersProvider = FutureProvider.autoDispose<List<McqPerson>>(
  (ref) => ref.watch(standardMcqsRepositoryProvider).reviewers(),
  retry: (retryCount, error) => null,
);

final myMcqReviewsProvider = FutureProvider.autoDispose<McqReviews>(
  (ref) => ref.watch(standardMcqsRepositoryProvider).myReviews(),
  retry: (retryCount, error) => null,
);

final mcqTermsProvider = FutureProvider.autoDispose
    .family<List<McqTerm>, McqLanguage>(
      (ref, language) =>
          ref.watch(standardMcqsRepositoryProvider).terms(language),
      retry: (retryCount, error) => null,
    );
