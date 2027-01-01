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

  Future<Team> create({required String name, required int gender}) async =>
      _team(
        await _apiClient.post<dynamic>(
          AppConstants.adminTeamsEndpoint,
          data: {'name': name, 'gender': gender},
        ),
      );

  /// Changes `name`, `gender` or `rhythm`. What [changes] leaves out is unchanged.
  Future<Team> update(int id, Map<String, Object?> changes) async =>
      _team(await _patch(AppConstants.adminTeamEndpoint(id), changes));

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

  Future<Team> setPosition(int id, int token, TeamPosition position) async =>
      _team(
        await _patch('${AppConstants.adminTeamEndpoint(id)}/members/$token', {
          'position': position.wire,
        }),
      );

  Future<Team> removeMember(int id, int token) async => _team(
    await _apiClient.post<dynamic>(
      '${AppConstants.adminTeamEndpoint(id)}/members/$token/remove',
    ),
  );

  Future<MyTeams> mine() async => MyTeams.fromJson(
    await _apiClient.get<dynamic>(AppConstants.myTeamsEndpoint),
  );

  /// HR chooses who stands in for the coordinator [coordinator].
  Future<Team> setStandIn(int id, int coordinator, int token) async => _team(
    await _apiClient.post<dynamic>(
      _standInPath(id, coordinator),
      data: {'token': token},
    ),
  );

  Future<Team> removeStandIn(int id, int coordinator) async => _team(
    await _apiClient.post<dynamic>('${_standInPath(id, coordinator)}/remove'),
  );

  /// The caller's own stand-in in team [id], by the membership's id.
  Future<void> chooseMyStandIn(int id, int memberId) =>
      _apiClient.post<dynamic>(
        AppConstants.myStandInEndpoint(id),
        data: {'member_id': memberId},
      );

  Future<void> removeMyStandIn(int id) =>
      _apiClient.post<dynamic>('${AppConstants.myStandInEndpoint(id)}/remove');

  String _standInPath(int id, int coordinator) =>
      '${AppConstants.adminTeamEndpoint(id)}/members/$coordinator/stand-in';

  Future<TeamGroup> createGroup({
    required String name,
    required int gender,
    required List<int> teamIds,
  }) async => _group(
    await _apiClient.post<dynamic>(
      AppConstants.adminTeamGroupsEndpoint,
      data: {'name': name, 'gender': gender, 'team_ids': teamIds},
    ),
  );

  /// Changes `name`, `lead_token`, `rhythm` or `team_ids` (the whole new set).
  Future<TeamGroup> updateGroup(int id, Map<String, Object?> changes) async =>
      _group(await _patch(AppConstants.adminTeamGroupEndpoint(id), changes));

  Future<void> closeGroup(int id) => _apiClient.post<dynamic>(
    '${AppConstants.adminTeamGroupEndpoint(id)}/close',
  );

  Future<Object?> _patch(String path, Map<String, Object?> data) async {
    try {
      return (await _apiClient.dio.patch<dynamic>(path, data: data)).data;
    } on DioException catch (e) {
      throw ApiException.fromDioException(e);
    }
  }

  TeamGroup _group(Object? body) =>
      TeamGroup.fromJson((body as Json)['group'] as Json);

  Team _team(Object? body) => Team.fromJson((body as Json)['team'] as Json);
}
