import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/connected_app.dart';

/// API calls for connected AI apps (535). The routes are fixed in
/// docs/specs/connector/contract.md.
class ConnectedAppsRepository {
  ConnectedAppsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  final ApiClient _apiClient;

  String _request(String id) =>
      '${AppConstants.connectedAppsEndpoint}/requests/${Uri.encodeComponent(id)}';

  String _text(Object? body, String field) {
    if (body is Map<String, dynamic> && body[field] is String) {
      return body[field] as String;
    }
    throw FormatException('connected apps: no $field');
  }

  /// The name of the app that asks to connect.
  Future<String> requestingApp(String id) async =>
      _text(await _apiClient.get<dynamic>(_request(id)), 'app');

  /// Allows the request. Answers the address to send the person back to.
  Future<String> allow(String id) async => _text(
    await _apiClient.post<dynamic>('${_request(id)}/allow'),
    'redirect',
  );

  /// Refuses the request. Answers the address to send the person back to.
  Future<String> refuse(String id) async => _text(
    await _apiClient.post<dynamic>('${_request(id)}/refuse'),
    'redirect',
  );

  Future<ConnectedApps> mine() async => ConnectedApps.fromJson(
    await _apiClient.get<dynamic>(AppConstants.connectedAppsEndpoint),
  );

  /// Everyone's connections; the server answers a super admin only.
  Future<List<ConnectedApp>> everyone() async => ConnectedApp.listFromJson(
    await _apiClient.get<dynamic>(AppConstants.adminConnectedAppsEndpoint),
  );

  Future<void> disconnect(int id) =>
      _apiClient.delete<dynamic>('${AppConstants.connectedAppsEndpoint}/$id');

  String _students(int id) =>
      '${AppConstants.connectedAppsEndpoint}/$id/students';

  /// Lets one connection ask about student attendance (REP-R118).
  Future<void> allowStudents(int id) => _apiClient.put<dynamic>(_students(id));

  Future<void> stopStudents(int id) =>
      _apiClient.delete<dynamic>(_students(id));

  Future<void> disconnectAny(int id) => _apiClient.delete<dynamic>(
    '${AppConstants.adminConnectedAppsEndpoint}/$id',
  );
}
