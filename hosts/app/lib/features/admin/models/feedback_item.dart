import '../../../core/utils/api_datetime.dart';
import '../../feedback/models/feedback_state.dart';

// A submitted feedback item in the reviewer queue (#891, #892, #893).

class FeedbackSender {
  const FeedbackSender({required this.name, this.token});

  final String name;
  final int? token;

  bool get isFormerMember => token == null;

  /// Returns "Name (token)" for active members, or "Former member" when token is null.
  String get displayName => token != null ? '$name ($token)' : name;

  factory FeedbackSender.fromJson(Map<String, dynamic> json) {
    return FeedbackSender(
      name: json['name'] as String? ?? 'Former member',
      token: json['token'] as int?,
    );
  }

  Map<String, dynamic> toJson() => {'name': name, 'token': token};
}

class FeedbackItem {
  const FeedbackItem({
    required this.id,
    required this.text,
    required this.createdAt,
    required this.sender,
    required this.isHandled,
    this.isStarted = false,
    this.handledAt,
    this.handledBy,
    this.toldAt,
    this.toldNote,
    this.releasedVersion,
    this.senderHasAccount = true,
    this.recordedBy,
    this.isOperational = false,
  });

  final int id;
  final String text;
  final DateTime createdAt;
  final FeedbackSender sender;
  final bool isHandled;

  /// Whether work had started (#459). It says nothing once [isHandled]; read
  /// [state] instead.
  final bool isStarted;
  final DateTime? handledAt;
  final int? handledBy;

  /// When the sender was told that their feedback is handled (#437). It stays
  /// when the item is marked unhandled: nobody is told twice.
  final DateTime? toldAt;
  final String? toldNote;

  /// The version the reviewer said it was released in.
  final String? releasedVersion;

  /// Whether a message can reach the sender. A blank name also reads "Former
  /// member", so this cannot be taken from [sender].
  final bool senderHasAccount;

  /// The reviewer who recorded a request made on WhatsApp (#460); null when the
  /// member sent it in the app.
  final FeedbackSender? recordedBy;

  /// Whether a person does it, such as closing a class, rather than a change to
  /// the app.
  final bool isOperational;

  FeedbackState get state {
    if (isHandled) return FeedbackState.closed;
    return isStarted ? FeedbackState.inProgress : FeedbackState.received;
  }

  FeedbackItem copyWith({
    int? id,
    String? text,
    DateTime? createdAt,
    FeedbackSender? sender,
    bool? isHandled,
    bool? isStarted,
    DateTime? handledAt,
    int? handledBy,
    bool clearHandled = false,
  }) {
    return FeedbackItem(
      id: id ?? this.id,
      text: text ?? this.text,
      createdAt: createdAt ?? this.createdAt,
      sender: sender ?? this.sender,
      isHandled: isHandled ?? this.isHandled,
      isStarted: isStarted ?? this.isStarted,
      handledAt: clearHandled ? null : handledAt ?? this.handledAt,
      handledBy: clearHandled ? null : handledBy ?? this.handledBy,
      toldAt: toldAt,
      toldNote: toldNote,
      releasedVersion: clearHandled ? null : releasedVersion,
      senderHasAccount: senderHasAccount,
      recordedBy: recordedBy,
      isOperational: isOperational,
    );
  }

  factory FeedbackItem.fromJson(Map<String, dynamic> json) {
    final recordedByJson = json['recordedBy'] as Map<String, dynamic>?;
    final senderJson = json['sender'] as Map<String, dynamic>? ?? {};
    final createdAtRaw = json['createdAt'] as String?;
    final handledAtRaw = json['handledAt'] as String?;

    return FeedbackItem(
      id: json['id'] as int,
      text: json['text'] as String? ?? '',
      createdAt: parseApiDateTime(createdAtRaw) ?? DateTime.now(),
      sender: FeedbackSender.fromJson(senderJson),
      isHandled: json['isHandled'] as bool? ?? false,
      isStarted:
          FeedbackState.fromWire(json['state']) == FeedbackState.inProgress,
      handledAt: parseApiDateTime(handledAtRaw),
      handledBy: json['handledBy'] as int?,
      toldAt: parseApiDateTime(json['toldAt'] as String?),
      toldNote: json['toldNote'] as String?,
      releasedVersion: json['releasedVersion'] as String?,
      senderHasAccount: json['senderHasAccount'] as bool? ?? true,
      recordedBy: recordedByJson == null
          ? null
          : FeedbackSender.fromJson(recordedByJson),
      isOperational: json['isOperational'] as bool? ?? false,
    );
  }
}

/// What the server did about telling the sender (`tellResult`).
enum TellResult {
  notAsked('not_asked'),
  alreadyHandled('already_handled'),
  alreadyTold('already_told'),
  noAccount('no_account'),
  told('told');

  const TellResult(this.wire);

  final String wire;

  static TellResult? fromWire(Object? value) {
    for (final result in values) {
      if (result.wire == value) return result;
    }
    return null;
  }
}

/// The answer to marking an item handled. [tellResult] is null when the server
/// does not say.
class HandledFeedback {
  const HandledFeedback(this.item, this.tellResult);

  final FeedbackItem item;
  final TellResult? tellResult;
}

/// One page of the queue as the server sends it, with the size of the whole queue.
class FeedbackPage {
  const FeedbackPage({
    required this.items,
    required this.unhandledCount,
    required this.handledCount,
    required this.page,
    required this.pageSize,
  });

  final List<FeedbackItem> items;
  final int unhandledCount;
  final int handledCount;
  final int page;
  final int pageSize;

  factory FeedbackPage.fromJson(Object? json) {
    if (json is! Map<String, dynamic> ||
        json['items'] is! List ||
        json['counts'] is! Map<String, dynamic>) {
      throw const FormatException('Unexpected feedback response');
    }
    final counts = json['counts'] as Map<String, dynamic>;
    return FeedbackPage(
      items: (json['items'] as List)
          .map((e) => FeedbackItem.fromJson(e as Map<String, dynamic>))
          .toList(),
      unhandledCount: counts['unhandled'] as int? ?? 0,
      handledCount: counts['handled'] as int? ?? 0,
      page: json['page'] as int? ?? 1,
      pageSize: json['pageSize'] as int? ?? 50,
    );
  }
}

/// The queue the screen shows: the pages loaded so far and the server's totals.
class FeedbackQueue {
  const FeedbackQueue({
    required this.items,
    required this.unhandledCount,
    required this.handledCount,
    required this.page,
    required this.pageSize,
  });

  final List<FeedbackItem> items;
  final int unhandledCount;
  final int handledCount;
  final int page;
  final int pageSize;

  bool get hasMore => page * pageSize < unhandledCount + handledCount;

  FeedbackQueue copyWith({
    List<FeedbackItem>? items,
    int? unhandledCount,
    int? handledCount,
    int? page,
  }) {
    return FeedbackQueue(
      items: items ?? this.items,
      unhandledCount: unhandledCount ?? this.unhandledCount,
      handledCount: handledCount ?? this.handledCount,
      page: page ?? this.page,
      pageSize: pageSize,
    );
  }
}
