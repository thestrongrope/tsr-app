import 'package:dio/dio.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/saved_report.dart';

/// API calls for saved reports (452). The server decides what the caller may
/// see, filters and orders.
class SavedReportsRepository {
  SavedReportsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  final ApiClient _apiClient;

  String _path(String key) =>
      '${AppConstants.savedReportsEndpoint}/${Uri.encodeComponent(key)}';

  Map<String, dynamic> _filters(int? gender, String? level, String? search) => {
    'gender': ?gender,
    'level': ?level,
    if (search != null && search.isNotEmpty) 'search': search,
  };

  Future<SavedReport> run(
    String key, {
    int? gender,
    String? level,
    String? search,
  }) async {
    final body = await _apiClient.get<dynamic>(
      _path(key),
      queryParameters: _filters(gender, level, search),
    );
    return SavedReport.fromJson(body);
  }

  Future<SavedRows> rows(
    String key,
    int id, {
    required String figure,
    required int gender,
  }) async {
    final body = await _apiClient.get<dynamic>(
      '${_path(key)}/rows/$id',
      queryParameters: {'figure': figure, 'gender': gender},
    );
    return SavedRows.fromJson(body);
  }

  /// The report as a file, `xlsx` or `pdf`, with the same filters as [run].
  Future<List<int>> download(
    String key, {
    required String format,
    int? gender,
    String? level,
    String? search,
  }) {
    return _apiClient.get<List<int>>(
      '${_path(key)}/download',
      queryParameters: {'format': format, ..._filters(gender, level, search)},
      options: Options(responseType: ResponseType.bytes),
    );
  }
}
