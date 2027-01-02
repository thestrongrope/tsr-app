import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/connected_app.dart';
import '../models/connected_change.dart';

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

  /// The app that asks to connect.
  Future<ConnectRequest> requestingApp(String id) async {
    final body = await _apiClient.get<dynamic>(_request(id));
    return (
      app: _text(body, 'app'),
      changes: body is Map<String, dynamic> && body['changes'] == true,
      feedback: body is Map<String, dynamic> && body['feedback'] == true,
      mcqs: body is Map<String, dynamic> && body['mcqs'] == true,
      // Only a server that says no gets the shorter words.
      reports: !(body is Map<String, dynamic> && body['reports'] == false),
    );
  }

  /// Allows the request, and with [changes], [feedback] or [mcqs] consents to
  /// those too. Answers the address to send the person back to.
  Future<String> allow(
    String id, {
    bool changes = false,
    bool feedback = false,
    bool mcqs = false,
  }) async => _text(
    await _apiClient.post<dynamic>(
      '${_request(id)}/allow',
      data: changes || feedback || mcqs
          ? {
              if (changes) 'changes': true,
              if (feedback) 'feedback': true,
              if (mcqs) 'mcqs': true,
            }
          : null,
    ),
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

  /// The changes AI apps have made; the server answers a super admin only.
  Future<ConnectedChangesPage> changes({int page = 1}) async =>
      ConnectedChangesPage.fromJson(
        await _apiClient.get<dynamic>(
          AppConstants.adminConnectedChangesEndpoint,
          queryParameters: {'page': page},
        ),
      );

  Future<void> disconnect(int id) =>
      _apiClient.delete<dynamic>('${AppConstants.connectedAppsEndpoint}/$id');

  Future<void> disconnectAny(int id) => _apiClient.delete<dynamic>(
    '${AppConstants.adminConnectedAppsEndpoint}/$id',
  );
}
