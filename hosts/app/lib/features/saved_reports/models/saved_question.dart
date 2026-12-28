// `GET /report-questions` (535): the person's latest queries, newest first.

import '../../../core/utils/api_datetime.dart';

/// One query kept by the server: what was asked, never the answer. Its [key]
/// opens it as a report does.
class SavedQuestion {
  const SavedQuestion({
    required this.key,
    required this.title,
    this.description = '',
    this.app,
    this.askedAt,
    this.times = 1,
    this.search,
    this.from,
    this.to,
    this.canSave = false,
    this.needsDays = false,
  });

  final String key;
  final String title;
  final String description;

  /// The AI app it was asked through.
  final String? app;
  final DateTime? askedAt;
  final int times;

  /// Kept beside the query, and passed when it is run.
  final String? search;
  final String? from;
  final String? to;

  /// False for one with a search, which a report cannot hold.
  final bool canSave;

  /// It has fixed days, so saving it asks how many days to cover.
  final bool needsDays;

  /// Throws [FormatException] when [body] is not a list of queries. A row
  /// without a key and a title is left out.
  static List<SavedQuestion> listFromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['questions'] is! List) {
      throw const FormatException('latest queries: unexpected response');
    }
    return [
      for (final q in body['questions'] as List)
        if (q is Map<String, dynamic> &&
            q['key'] is String &&
            q['title'] is String)
          SavedQuestion._fromJson(q),
    ];
  }

  factory SavedQuestion._fromJson(Map<String, dynamic> json) {
    String? text(String name) =>
        json[name] is String ? json[name] as String : null;
    return SavedQuestion(
      key: json['key'] as String,
      title: json['title'] as String,
      description: text('description') ?? '',
      app: text('app'),
      askedAt: parseApiDateTime(text('askedAt')),
      times: json['times'] is int ? json['times'] as int : 1,
      search: text('search'),
      from: text('from'),
      to: text('to'),
      canSave: json['canSave'] == true,
      needsDays: json['needsDays'] == true,
    );
  }
}
