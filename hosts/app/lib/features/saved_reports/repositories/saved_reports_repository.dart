import 'package:dio/dio.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/saved_report.dart';
import '../models/saved_report_list.dart';

/// API calls for saved reports (452). The server decides what the caller may
/// see, filters and orders.
class SavedReportsRepository {
  SavedReportsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  final ApiClient _apiClient;

  String _path(String key) =>
      '${AppConstants.savedReportsEndpoint}/${Uri.encodeComponent(key)}';

  Map<String, dynamic> _filters({
    int? gender,
    String? level,
    String? search,
    String? country,
    String? city,
    String? from,
    String? to,
  }) => {
    'gender': ?gender,
    'level': ?level,
    if (search != null && search.isNotEmpty) 'search': search,
    'country': ?country,
    'city': ?city,
    'from': ?from,
    'to': ?to,
  };

  /// The reports the reader may open, by group, in the server's order.
  Future<List<SavedReportGroup>> list() async => SavedReportGroup.listFromJson(
    await _apiClient.get<dynamic>(AppConstants.savedReportsEndpoint),
  );

  Future<SavedReport> run(
    String key, {
    int? gender,
    String? level,
    String? search,
    String? country,
    String? city,
    String? from,
    String? to,
  }) async {
    final body = await _apiClient.get<dynamic>(
      _path(key),
      queryParameters: _filters(
        gender: gender,
        level: level,
        search: search,
        country: country,
        city: city,
        from: from,
        to: to,
      ),
    );
    return SavedReport.fromJson(body);
  }

  Future<SavedRows> rows(
    String key,
    int id, {
    required String figure,
    required int gender,
    String? level,
    String? search,
    String? country,
    String? city,
    String? from,
    String? to,
  }) async {
    final body = await _apiClient.get<dynamic>(
      '${_path(key)}/rows/$id',
      queryParameters: {
        'figure': figure,
        ..._filters(
          gender: gender,
          level: level,
          search: search,
          country: country,
          city: city,
          from: from,
          to: to,
        ),
      },
    );
    return SavedRows.fromJson(body);
  }

  /// The message for one class. With [open] the server records the opening and
  /// adds the number; without it nothing is recorded.
  Future<SavedMessage> message(
    String key,
    int id, {
    required int gender,
    String? from,
    String? to,
    required bool open,
  }) async {
    final body = await _apiClient.post<dynamic>(
      '${_path(key)}/rows/$id/message',
      data: {'gender': gender, 'from': ?from, 'to': ?to, 'open': open},
    );
    return SavedMessage.fromJson(body);
  }

  /// The report as a file, `xlsx` or `pdf`, with the same filters as [run].
  Future<List<int>> download(
    String key, {
    required String format,
    int? gender,
    String? level,
    String? search,
    String? country,
    String? city,
    String? from,
    String? to,
  }) {
    return _apiClient.get<List<int>>(
      '${_path(key)}/download',
      queryParameters: {
        'format': format,
        ..._filters(
          gender: gender,
          level: level,
          search: search,
          country: country,
          city: city,
          from: from,
          to: to,
        ),
      },
      options: Options(responseType: ResponseType.bytes),
    );
  }
}
