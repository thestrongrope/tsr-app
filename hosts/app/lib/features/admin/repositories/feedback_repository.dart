import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/feedback_item.dart';

/// API calls for the feedback review queue (#891, #892, #893).
///
/// Gated by feedback:review.
class FeedbackRepository {
  final ApiClient _apiClient;

  FeedbackRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  /// Fetches one page of the queue (unhandled first), counting from 1.
  Future<FeedbackPage> fetchFeedback({int page = 1}) async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.adminFeedbackEndpoint,
      queryParameters: {'page': page},
    );
    return FeedbackPage.fromJson(body);
  }

  /// The longest note the server takes, in Unicode code points.
  static const maxNoteLength = 500;

  /// Marks a feedback item handled and, when [tellSender], sends its sender a
  /// message with the optional [note].
  Future<HandledFeedback> markHandled(
    int id, {
    required bool tellSender,
    String? note,
  }) async {
    final body = await _apiClient.post<dynamic>(
      AppConstants.adminFeedbackHandleEndpoint(id),
      data: {'tellSender': tellSender, 'note': note},
    );
    if (body is! Map<String, dynamic> ||
        body['item'] is! Map<String, dynamic>) {
      throw const FormatException('Expected item object in response');
    }
    return HandledFeedback(
      FeedbackItem.fromJson(body['item'] as Map<String, dynamic>),
      TellResult.fromWire(body['tellResult']),
    );
  }

  /// Marks a feedback item unhandled.
  Future<FeedbackItem> markUnhandled(int id) =>
      _mark(AppConstants.adminFeedbackUnhandleEndpoint(id));

  /// Marks an open item in progress, or puts it back to received (#459).
  Future<FeedbackItem> setStarted(int id, {required bool started}) => _mark(
    started
        ? AppConstants.adminFeedbackStartEndpoint(id)
        : AppConstants.adminFeedbackUnstartEndpoint(id),
  );

  Future<FeedbackItem> _mark(String endpoint) async {
    final body = await _apiClient.post<dynamic>(endpoint);
    if (body is! Map<String, dynamic> ||
        body['item'] is! Map<String, dynamic>) {
      throw const FormatException('Expected item object in response');
    }
    return FeedbackItem.fromJson(body['item'] as Map<String, dynamic>);
  }
}
