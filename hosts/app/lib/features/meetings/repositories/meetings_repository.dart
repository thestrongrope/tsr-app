import 'package:dio/dio.dart';
import 'package:intl/intl.dart';

import '../../../core/network/api_client.dart';
import '../models/meeting.dart';
import '../models/meeting_report.dart';

const _path = '/me/meetings';
const _reportPath = '/admin/meetings/report';

/// The API calls of team meetings (issue 200). The server decides who may do
/// each; every refusal carries its reason.
class MeetingsRepository {
  final ApiClient _apiClient;

  MeetingsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  /// The meetings as sent, of the UTC days [from] to [to], at most 100 days.
  Future<List<Json>> between(DateTime from, DateTime to) async {
    final day = DateFormat('yyyy-MM-dd');
    final body = await _apiClient.get<dynamic>(
      _path,
      queryParameters: {'from': day.format(from), 'to': day.format(to)},
    );
    return [for (final m in (body as Json)['meetings'] as List) m as Json];
  }

  Future<Meeting> get(int id) async =>
      _meeting(await _apiClient.get<dynamic>('$_path/$id'));

  /// Answers the first date.
  Future<Meeting> schedule(Map<String, Object?> meeting) async =>
      _meeting(await _apiClient.post<dynamic>(_path, data: meeting));

  /// What [changes] leaves out is unchanged.
  Future<void> change(int id, Map<String, Object?> changes) async {
    try {
      await _apiClient.dio.patch<dynamic>('$_path/$id', data: changes);
    } on DioException catch (e) {
      throw ApiException.fromDioException(e);
    }
  }

  /// [scope] is `one` or `following`.
  Future<void> cancel(int id, String reason, String scope) =>
      _apiClient.post<dynamic>(
        '$_path/$id/cancel',
        data: {'reason': reason, 'scope': scope},
      );

  /// The whole record: also a correction.
  Future<void> record(
    int id,
    List<({int number, MeetingMark? mark})> marks,
    String minutes,
  ) => _apiClient.post<dynamic>(
    '$_path/$id/record',
    data: {
      'marks': [
        for (final m in marks) {'number': m.number, 'mark': m.mark?.wire},
      ],
      'minutes': minutes,
    },
  );

  /// The name behind one whole member number.
  Future<String> lookUp(int id, int number) async {
    final body = await _apiClient.get<dynamic>(
      '$_path/$id/person',
      queryParameters: {'number': '$number'},
    );
    return (body as Json)['name'] as String;
  }

  Future<void> addPerson(int id, int number) =>
      _apiClient.post<dynamic>('$_path/$id/people', data: {'number': number});

  Future<void> removePerson(int id, int number) =>
      _apiClient.delete<dynamic>('$_path/$id/people/$number');

  /// HR's report of every open team and group, in the server's order.
  Future<MeetingReport> report() async =>
      MeetingReport.fromJson(await _apiClient.get<dynamic>(_reportPath));

  /// One team's or group's past meetings and shares.
  Future<ReportDetail> reportOf(ReportKind kind, int id) async =>
      ReportDetail.fromJson(
        await _apiClient.get<dynamic>('$_reportPath/${kind.path}/$id'),
      );

  Meeting _meeting(Object? body) =>
      Meeting.fromJson((body as Json)['meeting'] as Json);
}
