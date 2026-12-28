import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/syllabus_copies.dart';

/// The API calls of syllabus hard copies (issue 400): the class's teacher asks
/// and cancels, a holder of the handling right closes. The server decides who
/// may do each; every refusal is an `ApiException` with its reason.
class SyllabusCopiesRepository {
  final ApiClient _apiClient;

  SyllabusCopiesRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  Future<ClassCopies> ofClass(int classId) async => ClassCopies.fromJson(
    await _apiClient.get<dynamic>(
      AppConstants.classSyllabusCopiesEndpoint(classId),
    ),
  );

  Future<void> request(
    int classId, {
    required int itemId,
    required int copies,
    required String note,
  }) => _apiClient.post<dynamic>(
    AppConstants.classSyllabusCopiesEndpoint(classId),
    data: {'syllabusId': itemId, 'copies': copies, 'note': note},
  );

  Future<void> cancel(int classId, int requestId) => _apiClient.post<dynamic>(
    '${AppConstants.classSyllabusCopiesEndpoint(classId)}/$requestId/cancel',
  );

  /// The requests the member handles; [status] null for every status.
  Future<CopiesDesk> desk(String? status) async => CopiesDesk.fromJson(
    await _apiClient.get<dynamic>(
      AppConstants.adminSyllabusCopiesEndpoint,
      queryParameters: {'status': ?status},
    ),
  );

  /// Marks an open request `fulfilled` or `declined`.
  Future<void> close(int requestId, String status, String note) =>
      _apiClient.post<dynamic>(
        '${AppConstants.adminSyllabusCopiesEndpoint}/$requestId/close',
        data: {'status': status, 'note': note},
      );
}
