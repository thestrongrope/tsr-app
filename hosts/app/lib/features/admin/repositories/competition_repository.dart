import 'dart:typed_data';

import 'package:dio/dio.dart';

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

  /// Puts or replaces the quiz's banner or winners frame (`banner`, `frame`)
  /// and answers its new address. The server tells a JPG or PNG by its content.
  Future<String?> uploadPicture(int id, String slot, Uint8List bytes) =>
      _upload(AppConstants.competitionPictureEndpoint(id, slot), bytes);

  Future<String?> removePicture(int id, String slot) =>
      _remove(AppConstants.competitionPictureEndpoint(id, slot));

  /// Every theme, by name.
  Future<List<CompetitionTheme>> themes() async => CompetitionTheme.list(
    await _apiClient.get<dynamic>(AppConstants.competitionThemesEndpoint),
  );

  Future<CompetitionTheme> createTheme(String name, String rulesText) async =>
      CompetitionTheme.fromJson(
        await _apiClient.post<dynamic>(
          AppConstants.competitionThemesEndpoint,
          data: {'name': name, 'rules_text': rulesText},
        ),
      );

  Future<CompetitionTheme> saveTheme(
    int id, {
    required int version,
    required String name,
    required String rulesText,
  }) async => CompetitionTheme.fromJson(
    await _apiClient.put<dynamic>(
      AppConstants.competitionThemeEndpoint(id),
      data: {'version': version, 'name': name, 'rules_text': rulesText},
    ),
  );

  Future<void> removeTheme(int id) async {
    await _apiClient.delete<dynamic>(AppConstants.competitionThemeEndpoint(id));
  }

  Future<String?> uploadThemePicture(int id, String slot, Uint8List bytes) =>
      _upload(AppConstants.competitionThemePictureEndpoint(id, slot), bytes);

  Future<String?> removeThemePicture(int id, String slot) =>
      _remove(AppConstants.competitionThemePictureEndpoint(id, slot));

  /// Copies the theme into the quiz; no theme ([themeId] null) only empties
  /// the quiz's theme name. [replace] agrees that what the quiz has is replaced.
  Future<Competition> pickTheme(
    int id, {
    required int version,
    required int? themeId,
    required bool replace,
  }) async => Competition.fromJson(
    await _apiClient.post<dynamic>(
      AppConstants.competitionThemeOfQuizEndpoint(id),
      data: {'version': version, 'theme_id': themeId, 'replace': replace},
    ),
  );

  Future<String?> _upload(String path, Uint8List bytes) async => _address(
    await _apiClient.put<dynamic>(
      path,
      data: bytes,
      options: Options(contentType: 'application/octet-stream'),
    ),
  );

  Future<String?> _remove(String path) async =>
      _address(await _apiClient.delete<dynamic>(path));

  static String? _address(Object? answer) =>
      (answer as Map<String, dynamic>)['url'] as String?;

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

  /// Puts every drawn, unpublished winner on the public page. [latestWinner]
  /// is the report's own, so winners drawn since are refused, not published.
  Future<CompetitionRun> publish(int id, int latestWinner) async =>
      CompetitionRun.fromJson(
        await _apiClient.post<dynamic>(
          AppConstants.competitionPublishEndpoint(id),
          data: {'latest_winner': latestWinner},
        ),
      );

  /// [kind] is `mega` or `mega_student` for a Mega quiz's overall winners;
  /// without it, the Grand draw or the daily one.
  Future<CompetitionRun> draw(
    int id, {
    required bool again,
    String? kind,
  }) async => CompetitionRun.fromJson(
    await _apiClient.post<dynamic>(
      AppConstants.competitionDrawEndpoint(id),
      data: {'again': again, 'kind': ?kind},
    ),
  );

  /// Closes all entries, or opens them again.
  Future<CompetitionRun> setEntries(
    int id, {
    required bool open,
    required int version,
  }) async => CompetitionRun.fromJson(
    await _apiClient.post<dynamic>(
      AppConstants.competitionEntriesEndpoint(id),
      data: {'open': open, 'version': version},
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

  /// Members with an account, by part of their name or by number.
  Future<List<CompetitionMember>> searchMembers(String term) async {
    final answer = await _apiClient.get<dynamic>(
      AppConstants.competitionMembersEndpoint,
      queryParameters: {'q': term},
    );
    return CompetitionMember.list((answer as Map<String, dynamic>)['members']);
  }

  /// Invites a member to try a quiz in testing, or takes them off.
  Future<CompetitionRun> invite(
    int id,
    int token, {
    required bool invited,
  }) async => CompetitionRun.fromJson(
    await _apiClient.put<dynamic>(
      AppConstants.competitionInvitedEndpoint(id, token),
      data: {'invited': invited},
    ),
  );
}
