import 'package:flutter/foundation.dart';

import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/my_feedback_item.dart';

/// A member's own feedback: sending it (`POST /feedback`) and reading it back
/// (`GET /feedback`).
class FeedbackRepository {
  FeedbackRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  static const endpoint = AppConstants.feedbackEndpoint;

  /// The most the server accepts in one message.
  static const maxLength = 2000;

  final ApiClient _apiClient;

  /// Sends [text] under [clientId]. Sending the same [clientId] again returns
  /// the stored message rather than a second one. Returns the server's id.
  Future<int> send(String clientId, String text) async {
    try {
      final response = await _apiClient.post<Map<String, dynamic>>(
        endpoint,
        data: {'clientId': clientId, 'text': text},
      );
      return response['id'] as int;
    } catch (e) {
      debugPrint('Error sending feedback: $e');
      rethrow;
    }
  }

  /// One page of what the member has sent, newest first, counting from 1.
  Future<MyFeedbackList> fetchMine({int page = 1}) async {
    final body = await _apiClient.get<dynamic>(
      endpoint,
      queryParameters: {'page': page},
    );
    return MyFeedbackList.fromJson(body);
  }
}
