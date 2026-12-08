import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/quiz_stats.dart';

/// API calls behind the quiz statistics (QSTATS-R1 to R7). The server checks
/// `quiz:admin`; hiding the entry is a courtesy. A refusal arrives as an
/// `ApiException` with the server's words.
class QuizStatsRepository {
  final ApiClient _apiClient;

  QuizStatsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  /// The flags go as PHP's truthy `1`, and only when set.
  Map<String, dynamic> _flags(bool onlyWinners, bool onlyStudents) => {
    if (onlyWinners) 'only_winners': 1,
    if (onlyStudents) 'only_students': 1,
  };

  Future<QuizStats> stats({
    bool onlyWinners = false,
    bool onlyStudents = false,
  }) async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.quizAdminStatsEndpoint,
      queryParameters: _flags(onlyWinners, onlyStudents),
    );
    return QuizStats.fromJson(body);
  }

  /// One page (from 1) of the members of [city], or the winners when [city]
  /// is `winners`.
  Future<QuizStatsMembersPage> members({
    required String city,
    bool onlyWinners = false,
    bool onlyStudents = false,
    int page = 1,
  }) async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.quizAdminStatsMembersEndpoint,
      queryParameters: {
        'city': city,
        ..._flags(onlyWinners, onlyStudents),
        'page': page,
      },
    );
    return QuizStatsMembersPage.fromJson(body);
  }
}
