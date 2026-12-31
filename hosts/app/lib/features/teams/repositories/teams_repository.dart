import 'package:dio/dio.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/teams.dart';

/// The API calls of teams (issue 200). The server decides who may do each and
/// which side they reach; every refusal carries its reason.
class TeamsRepository {
  final ApiClient _apiClient;

  TeamsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  Future<TeamsList> list() async => TeamsList.fromJson(
    await _apiClient.get<dynamic>(AppConstants.adminTeamsEndpoint),
  );

  Future<Team> create({
    required String name,
    required int gender,
    int? parentId,
  }) async => _team(
    await _apiClient.post<dynamic>(
      AppConstants.adminTeamsEndpoint,
      data: {'name': name, 'gender': gender, 'parent_id': ?parentId},
    ),
  );

  /// Changes `name`, `gender` or `parent_id` (null clears the parent). What
  /// [changes] leaves out is unchanged.
  Future<Team> update(int id, Map<String, Object?> changes) async {
    try {
      final response = await _apiClient.dio.patch<dynamic>(
        AppConstants.adminTeamEndpoint(id),
        data: changes,
      );
      return _team(response.data);
    } on DioException catch (e) {
      throw ApiException.fromDioException(e);
    }
  }

  Future<void> close(int id) =>
      _apiClient.post<dynamic>('${AppConstants.adminTeamEndpoint(id)}/close');

  Future<List<Person>> search(String query) async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.adminTeamPeopleEndpoint,
      queryParameters: {'q': query},
    );
    return [
      for (final p in (body as Json)['people'] as List)
        Person.fromJson(p as Json),
    ];
  }

  Future<PersonRecord> person(int token) async => PersonRecord.fromJson(
    await _apiClient.get<dynamic>(
      '${AppConstants.adminTeamPeopleEndpoint}/$token',
    ),
  );

  Future<Team> addMember(int id, int token, TeamPosition position) async =>
      _team(
        await _apiClient.post<dynamic>(
          '${AppConstants.adminTeamEndpoint(id)}/members',
          data: {'token': token, 'position': position.wire},
        ),
      );

  Future<Team> setPosition(int id, int token, TeamPosition position) async {
    try {
      final response = await _apiClient.dio.patch<dynamic>(
        '${AppConstants.adminTeamEndpoint(id)}/members/$token',
        data: {'position': position.wire},
      );
      return _team(response.data);
    } on DioException catch (e) {
      throw ApiException.fromDioException(e);
    }
  }

  Future<Team> removeMember(int id, int token) async => _team(
    await _apiClient.post<dynamic>(
      '${AppConstants.adminTeamEndpoint(id)}/members/$token/remove',
    ),
  );

  Future<List<MyTeam>> mine() async {
    final body = await _apiClient.get<dynamic>(AppConstants.myTeamsEndpoint);
    return [
      for (final t in (body as Json)['teams'] as List)
        MyTeam.fromJson(t as Json),
    ];
  }

  Team _team(Object? body) => Team.fromJson((body as Json)['team'] as Json);
}
