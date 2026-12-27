import '../../../core/utils/api_datetime.dart';
import 'feedback_state.dart';

/// One message of the signed-in member's own (#459).
class MyFeedbackItem {
  const MyFeedbackItem({
    required this.id,
    required this.text,
    required this.createdAt,
    required this.state,
    this.note,
    this.releasedVersion,
  });

  final int id;
  final String text;
  final DateTime? createdAt;
  final FeedbackState state;

  /// What TSR told the member, while the item is closed.
  final String? note;

  /// The version it was released in, while the item is closed.
  final String? releasedVersion;

  factory MyFeedbackItem.fromJson(Map<String, dynamic> json) => MyFeedbackItem(
    id: json['id'] as int,
    text: json['text'] as String? ?? '',
    createdAt: parseApiDateTime(json['createdAt'] as String?),
    state: FeedbackState.fromWire(json['state']) ?? FeedbackState.received,
    note: json['note'] as String?,
    releasedVersion: json['releasedVersion'] as String?,
  );
}

/// The pages of the member's feedback loaded so far, newest first. [total] is
/// the size of the whole list on the server.
class MyFeedbackList {
  const MyFeedbackList({
    required this.items,
    required this.total,
    required this.page,
    required this.pageSize,
  });

  final List<MyFeedbackItem> items;
  final int total;
  final int page;
  final int pageSize;

  bool get hasMore => page * pageSize < total;

  factory MyFeedbackList.fromJson(Object? json) {
    if (json is! Map<String, dynamic> || json['items'] is! List) {
      throw const FormatException('Unexpected feedback response');
    }
    return MyFeedbackList(
      items: [
        for (final item in json['items'] as List)
          MyFeedbackItem.fromJson(item as Map<String, dynamic>),
      ],
      total: json['total'] as int,
      page: json['page'] as int,
      pageSize: json['pageSize'] as int,
    );
  }
}
