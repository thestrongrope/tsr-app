import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/pending_class_forms.dart';

/// The conduction forms a member's own classes have pending, for Home.
class PendingFormsRepository {
  PendingFormsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  final ApiClient _apiClient;

  Future<List<PendingClassForms>> getPendingForms() async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.pendingFormsEndpoint,
    );
    final items = (body as Map<String, dynamic>)['items'] as List<dynamic>;
    return items
        .map((i) => PendingClassForms.fromJson(i as Map<String, dynamic>))
        .toList();
  }
}
