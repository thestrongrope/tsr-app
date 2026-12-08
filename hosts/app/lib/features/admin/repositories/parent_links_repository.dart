import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/parent_links.dart';

/// API calls behind the staff parent links list (GRD-R20, GRD-R21). The
/// server checks `parents:manage`; hiding the screen is a courtesy.
class ParentLinksRepository {
  final ApiClient _apiClient;

  ParentLinksRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  /// One page (counting from 1, the server's default size), narrowed to links
  /// of [token] when given.
  Future<ParentLinksPage> list({int? token, int page = 1}) async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.adminParentLinksEndpoint,
      queryParameters: {'token': ?token, 'page': page},
    );
    return ParentLinksPage.fromJson(body);
  }

  /// Ends an active link. Throws an `ApiException` (403, 404) with the
  /// server's `detail`.
  Future<void> revoke(int id) async {
    await _apiClient.delete<dynamic>(AppConstants.adminParentLinkEndpoint(id));
  }
}
