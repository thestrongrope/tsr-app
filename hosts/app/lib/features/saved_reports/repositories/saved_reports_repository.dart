import 'package:dio/dio.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/report_draft.dart';
import '../models/report_history.dart';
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

  String _questionPath(String key) =>
      '${AppConstants.reportQuestionsEndpoint}/${Uri.encodeComponent(key)}';

  String _historyPath(String key) =>
      '${AppConstants.reportHistoryEndpoint}/${Uri.encodeComponent(key)}';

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

  /// With [opened], the server keeps this as a run of its own (621).
  Future<SavedReport> run(
    String key, {
    bool opened = false,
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
      queryParameters: {
        ..._filters(
          gender: gender,
          level: level,
          search: search,
          country: country,
          city: city,
          from: from,
          to: to,
        ),
        if (opened) 'opened': 1,
      },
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

  /// Everything a report can be made of.
  Future<ReportFigures> figures() async => ReportFigures.fromJson(
    await _apiClient.get<dynamic>(
      '${AppConstants.savedReportsEndpoint}/figures',
    ),
  );

  /// What a change or a copy of the report starts from.
  Future<ReportDraft> definition(String key) async => ReportDraft.fromJson(
    await _apiClient.get<dynamic>('${_path(key)}/definition'),
  );

  /// The report [definition] would be. Nothing is saved.
  Future<SavedReport> preview(Map<String, dynamic> definition) async =>
      SavedReport.fromJson(
        await _apiClient.post<dynamic>(
          '${AppConstants.savedReportsEndpoint}/preview',
          data: definition,
        ),
      );

  /// Saves a new report, or with [key] changes that one. Answers its key.
  Future<String> save(Map<String, dynamic> definition, {String? key}) async {
    final body = key == null
        ? await _apiClient.post<dynamic>(
            AppConstants.savedReportsEndpoint,
            data: definition,
          )
        : await _apiClient.put<dynamic>(_path(key), data: definition);
    return _keyOf(body);
  }

  String _keyOf(dynamic body) {
    if (body is! Map<String, dynamic> || body['key'] is! String) {
      throw const FormatException('saved report: no key');
    }
    return body['key'] as String;
  }

  Future<void> setShared(String key, {required bool shared}) => _apiClient
      .put<dynamic>('${_path(key)}/sharing', data: {'shared': shared});

  Future<void> remove(String key) => _apiClient.delete<dynamic>(_path(key));

  /// The latest [count] entries of the history, newest first.
  Future<List<HistoryEntry>> history(int count) async =>
      HistoryEntry.listFromJson(
        await _apiClient.get<dynamic>(
          AppConstants.reportHistoryEndpoint,
          queryParameters: {'count': count},
        ),
      );

  /// The latest [count] runs of one entry.
  Future<ReportRuns> runs(String key, int count) async => ReportRuns.fromJson(
    await _apiClient.get<dynamic>(
      _historyPath(key),
      queryParameters: {'count': count},
    ),
  );

  /// Removes an entry with all its runs; a question goes with it.
  Future<void> removeHistory(String key) =>
      _apiClient.delete<dynamic>(_historyPath(key));

  Future<void> removeRun(String key, int id) =>
      _apiClient.delete<dynamic>('${_historyPath(key)}/runs/$id');

  /// Saves a latest query as a report of one's own. Answers its key. [days] is
  /// for one with fixed days.
  Future<String> saveQuestion(
    String key, {
    required String shortName,
    int? days,
  }) async => _keyOf(
    await _apiClient.post<dynamic>(
      '${_questionPath(key)}/save',
      data: {'shortName': shortName, 'days': ?days},
    ),
  );

  /// A null [shortName] clears it.
  Future<void> setShortName(String key, String? shortName) => _apiClient
      .put<dynamic>('${_path(key)}/short-name', data: {'shortName': shortName});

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
