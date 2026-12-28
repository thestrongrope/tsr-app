import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/feedback_item.dart';
import '../models/feedback_member.dart';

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

  /// The longest request the server takes, in Unicode code points.
  static const maxRequestLength = 2000;

  /// The most members one search answers.
  static const maxMembers = 20;

  /// The members with an account whose name holds [q], or whose number it is
  /// (#460).
  Future<List<FeedbackMember>> searchMembers(String q) async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.adminFeedbackMembersEndpoint,
      queryParameters: {'q': q},
    );
    if (body is! Map<String, dynamic> || body['members'] is! List) {
      throw const FormatException('Expected members in response');
    }
    return [
      for (final member in body['members'] as List)
        FeedbackMember.fromJson(member as Map<String, dynamic>),
    ];
  }

  /// Records a WhatsApp request as the feedback of [memberToken] (#460). The
  /// same [clientId] with the same content again returns the stored item.
  Future<FeedbackItem> record({
    required String clientId,
    required int memberToken,
    required String text,
    required bool operational,
  }) => _mark(
    AppConstants.adminFeedbackEndpoint,
    data: {
      'clientId': clientId,
      'memberToken': memberToken,
      'text': text,
      'operational': operational,
    },
  );

  /// The longest note the server takes, in Unicode code points.
  static const maxNoteLength = 500;

  /// A released version as the server takes it: N.N.N.
  static final releasedVersionPattern = RegExp(
    r'^[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}$',
  );

  /// Marks a feedback item handled and, when [tellSender], sends its sender a
  /// message with the optional [note]. [releasedVersion] is stored with the
  /// mark, told or not.
  Future<HandledFeedback> markHandled(
    int id, {
    required bool tellSender,
    String? note,
    String? releasedVersion,
  }) async {
    final body = await _apiClient.post<dynamic>(
      AppConstants.adminFeedbackHandleEndpoint(id),
      data: {
        'tellSender': tellSender,
        'note': note,
        'releasedVersion': releasedVersion,
      },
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

  Future<FeedbackItem> _mark(String endpoint, {Object? data}) async {
    final body = await _apiClient.post<dynamic>(endpoint, data: data);
    if (body is! Map<String, dynamic> ||
        body['item'] is! Map<String, dynamic>) {
      throw const FormatException('Expected item object in response');
    }
    return FeedbackItem.fromJson(body['item'] as Map<String, dynamic>);
  }
}
