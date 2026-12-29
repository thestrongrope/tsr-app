import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/competition.dart';
import '../models/competition_run.dart';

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
    bool confirmEntries = false,
  }) async => CompetitionQuestions.fromJson(
    await _apiClient.put<dynamic>(
      AppConstants.competitionQuestionsEndpoint(id, episode),
      data: {
        'version': version,
        'confirm_entries': confirmEntries,
        'questions': [for (final question in questions) question.toJson()],
      },
    ),
  );

  Future<CompetitionRun> run(int id) async => CompetitionRun.fromJson(
    await _apiClient.get<dynamic>(AppConstants.competitionRunEndpoint(id)),
  );

  Future<CompetitionRun> setState(int id, String state, int version) async =>
      CompetitionRun.fromJson(
        await _apiClient.post<dynamic>(
          AppConstants.competitionStateEndpoint(id),
          data: {'state': state, 'version': version},
        ),
      );

  Future<CompetitionRun> clearTestEntries(int id) async =>
      CompetitionRun.fromJson(
        await _apiClient.post<dynamic>(
          AppConstants.competitionClearEndpoint(id),
          data: const <String, dynamic>{},
        ),
      );

  Future<CompetitionRun> draw(int id, {required bool again}) async =>
      CompetitionRun.fromJson(
        await _apiClient.post<dynamic>(
          AppConstants.competitionDrawEndpoint(id),
          data: {'again': again},
        ),
      );

  Future<CompetitionRun> leftOut(
    int id,
    int token, {
    required bool out,
  }) async => CompetitionRun.fromJson(
    await _apiClient.put<dynamic>(
      AppConstants.competitionLeftOutEndpoint(id, token),
      data: {'left_out': out},
    ),
  );
}
