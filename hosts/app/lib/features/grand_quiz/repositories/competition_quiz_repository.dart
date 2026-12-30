import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/competition_quiz.dart';

/// Taking part in a quiz of our own. The server decides what a member may see
/// and whether an entry is still taken.
class CompetitionQuizRepository {
  CompetitionQuizRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  final ApiClient _apiClient;

  Future<QuizOverview> overview(int id) async => QuizOverview.fromJson(
    await _apiClient.get<dynamic>(AppConstants.quizOverviewEndpoint(id)),
  );

  Future<QuizEpisodeView> episode(int id, int number) async =>
      QuizEpisodeView.fromJson(
        await _apiClient.get<dynamic>(
          AppConstants.quizEpisodeEndpoint(id, number),
        ),
      );

  /// Sends the one entry: the chosen option (from 1) by question id. Sending
  /// again answers with the first entry.
  Future<QuizEpisodeView> enter(
    int id,
    int number,
    Map<int, int> answers,
  ) async => QuizEpisodeView.fromJson(
    await _apiClient.post<dynamic>(
      AppConstants.quizEntryEndpoint(id, number),
      data: {
        'answers': [
          for (final MapEntry(:key, :value) in answers.entries)
            {'question_id': key, 'option': value},
        ],
      },
    ),
  );

  Future<QuizRules> rules(int id) async => QuizRules.fromJson(
    await _apiClient.get<dynamic>(AppConstants.quizRulesEndpoint(id)),
  );

  Future<QuizWinnersPage> winners(int id) async => QuizWinnersPage.fromJson(
    await _apiClient.get<dynamic>(AppConstants.quizWinnersEndpoint(id)),
  );
}

/// The repository, as a provider so a test can stand in for the network.
final competitionQuizRepositoryProvider = Provider<CompetitionQuizRepository>(
  (ref) => CompetitionQuizRepository(),
);
