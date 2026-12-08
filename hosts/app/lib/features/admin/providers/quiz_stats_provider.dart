import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../repositories/quiz_stats_repository.dart';

/// The repository, as a provider so a test can stand in for the network.
final quizStatsRepositoryProvider = Provider<QuizStatsRepository>(
  (ref) => QuizStatsRepository(),
);
