import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/competition.dart';

/// API calls behind preparing a quiz of our own. The server checks
/// `quiz:admin` on every route and refuses a save made on an older version.
class CompetitionRepository {
  final ApiClient _apiClient;

  CompetitionRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  Future<CompetitionPage> list(int page) async => CompetitionPage.fromJson(
    await _apiClient.get<dynamic>(
      AppConstants.competitionsEndpoint,
      queryParameters: {'page': page},
    ),
  );

  Future<Competition> create(String kind) async => Competition.fromJson(
    await _apiClient.post<dynamic>(
      AppConstants.competitionsEndpoint,
      data: {'kind': kind},
    ),
  );

  Future<Competition> get(int id) async => Competition.fromJson(
    await _apiClient.get<dynamic>(AppConstants.competitionEndpoint(id)),
  );

  Future<Competition> save(int id, Map<String, dynamic> body) async =>
      Competition.fromJson(
        await _apiClient.put<dynamic>(
          AppConstants.competitionEndpoint(id),
          data: body,
        ),
      );

  Future<Competition> copy(int id) async => Competition.fromJson(
    await _apiClient.post<dynamic>(AppConstants.competitionCopyEndpoint(id)),
  );

  Future<CompetitionQuestions> questions(int id, int episode) async =>
      CompetitionQuestions.fromJson(
        await _apiClient.get<dynamic>(
          AppConstants.competitionQuestionsEndpoint(id, episode),
        ),
      );

  Future<CompetitionQuestions> saveQuestions(
    int id,
    int episode, {
    required int version,
    required List<CompetitionQuestion> questions,
  }) async => CompetitionQuestions.fromJson(
    await _apiClient.put<dynamic>(
      AppConstants.competitionQuestionsEndpoint(id, episode),
      data: {
        'version': version,
        'questions': [for (final question in questions) question.toJson()],
      },
    ),
  );
}
