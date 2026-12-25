// ignore_for_file: invalid_annotation_target

import 'package:freezed_annotation/freezed_annotation.dart';

part 'notification_history.freezed.dart';
part 'notification_history.g.dart';

/// The audience of a stored notification. It is kept as its sender wrote it, so
/// the list may hold numbers, and the API answers null for one it cannot read
/// and [] for an empty one: one odd row must not stop the page from loading.
TargetAudienceCriteria _criteria(Object? raw) {
  if (raw is! Map<String, dynamic>) {
    return const TargetAudienceCriteria(type: '');
  }
  final type = raw['type'];
  final value = raw['value'];
  return TargetAudienceCriteria(
    type: type is String ? type : '',
    value: value is List
        ? [
            for (final item in value)
              if (item != null) '$item',
          ]
        : null,
  );
}

/// Notification history model representing a sent notification record
@freezed
sealed class NotificationHistory with _$NotificationHistory {
  const factory NotificationHistory({
    @JsonKey(name: 'notification_id') required int notificationId,
    required String title,
    required String body,
    @JsonKey(name: 'target_audience_criteria', fromJson: _criteria)
    required TargetAudienceCriteria targetAudienceCriteria,
    @JsonKey(name: 'device_count') required int deviceCount,
    @JsonKey(name: 'success_count') required int successCount,
    @JsonKey(name: 'failure_count') required int failureCount,
    @JsonKey(name: 'sent_at') required String sentAt,

    /// Empty when the system sent it, or the sender has no name or account now.
    @JsonKey(name: 'sender_name') @Default('') String senderName,
    @JsonKey(name: 'sender_email') @Default('') String senderEmail,

    /// Where the notification opens in the app, when it has a link.
    @JsonKey(name: 'action_link') String? actionLink,

    /// Who it went to, in words ("Students of a class"), then the classes,
    /// levels or teacher by name. Empty when an older server does not send it.
    @JsonKey(name: 'audience_summary') @Default('') String audienceSummary,
    @JsonKey(name: 'audience_items') @Default([]) List<String> audienceItems,

    /// How many people have it in their inbox.
    @JsonKey(name: 'recipient_count') @Default(0) int recipientCount,
  }) = _NotificationHistory;

  factory NotificationHistory.fromJson(Map<String, dynamic> json) =>
      _$NotificationHistoryFromJson(json);
}

/// Target audience criteria model
@freezed
sealed class TargetAudienceCriteria with _$TargetAudienceCriteria {
  const factory TargetAudienceCriteria({
    required String type,
    List<String>? value,
  }) = _TargetAudienceCriteria;

  factory TargetAudienceCriteria.fromJson(Map<String, dynamic> json) =>
      _$TargetAudienceCriteriaFromJson(json);
}

/// Response model for notification history API
@freezed
sealed class NotificationHistoryResponse with _$NotificationHistoryResponse {
  const factory NotificationHistoryResponse({
    required List<NotificationHistory> notifications,
    required int limit,
    required int offset,
    required int count,
  }) = _NotificationHistoryResponse;

  factory NotificationHistoryResponse.fromJson(Map<String, dynamic> json) =>
      _$NotificationHistoryResponseFromJson(json);
}
