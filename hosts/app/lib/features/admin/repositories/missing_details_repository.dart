import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/missing_details.dart';

/// The API call behind the Classes with missing details list (issue 389). The
/// server decides which classes the member may see; hiding the card is a
/// courtesy.
class MissingDetailsRepository {
  final ApiClient _apiClient;

  MissingDetailsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  /// The active classes in the member's reach that lack a start date, language
  /// or city. Throws an `ApiException`: 403 without the right to update classes.
  Future<List<MissingDetailsClass>> getClasses() async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.adminClassesMissingDetailsEndpoint,
    );
    return MissingDetailsClass.listFromJson(body);
  }
}
