import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/pending_mcq.dart';

/// The conduction forms and the MCQs not attempted in a member's own classes,
/// for Home.
class PendingFormsRepository {
  PendingFormsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  final ApiClient _apiClient;

  Future<PendingReminders> getPending() async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.pendingFormsEndpoint,
    );
    return PendingReminders.fromJson(body as Map<String, dynamic>);
  }
}
