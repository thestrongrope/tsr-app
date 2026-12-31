// `GET /report-history` and `.../{key}` (621): what the person ran, never the
// rows. An entry is one report or query; its runs are the times it was run.

import '../../../core/utils/api_datetime.dart';

String? _text(Map<String, dynamic> json, String name) =>
    json[name] is String ? json[name] as String : null;

int? _number(Map<String, dynamic> json, String name) =>
    json[name] is int ? json[name] as int : null;

/// One run: when, with which filters and dates, and from where. A question
/// kept before the history began has its search and dates, but no [id].
class ReportRun {
  const ReportRun({
    this.id,
    this.ranAt,
    this.app,
    this.gender,
    this.level,
    this.country,
    this.city,
    this.search,
    this.from,
    this.to,
    this.datesChosen = false,
    this.rows,
  });

  final int? id;
  final DateTime? ranAt;

  /// The AI app it was run through; null for TSR.
  final String? app;

  /// 1 gents, 2 ladies.
  final int? gender;
  final String? level;
  final String? country;
  final String? city;
  final String? search;

  /// The days used; chosen by the person only with [datesChosen], otherwise
  /// the report's usual period at that time.
  final String? from;
  final String? to;
  final bool datesChosen;
  final int? rows;

  factory ReportRun.fromJson(Map<String, dynamic> json) => ReportRun(
    id: _number(json, 'id'),
    ranAt: parseApiDateTime(_text(json, 'ranAt')),
    app: _text(json, 'app'),
    gender: _number(json, 'gender'),
    level: _text(json, 'level'),
    country: _text(json, 'country'),
    city: _text(json, 'city'),
    search: _text(json, 'search'),
    from: _text(json, 'from'),
    to: _text(json, 'to'),
    datesChosen: json['datesChosen'] == true,
    rows: _number(json, 'rows'),
  );
}

/// One report or query of the history. Its [key] opens it as a report does.
class HistoryEntry {
  const HistoryEntry({
    required this.key,
    required this.title,
    this.description = '',
    this.app,
    this.lastRunAt,
    this.times = 1,
    this.canOpen = false,
    this.canSave = false,
    this.needsDays = false,
    this.last,
  });

  final String key;
  final String title;
  final String description;

  /// The AI app it was last run through; null for TSR.
  final String? app;
  final DateTime? lastRunAt;
  final int times;

  /// False for a question about one student, and for a report that is gone or
  /// no longer the person's to open.
  final bool canOpen;

  final bool canSave;

  /// It has fixed days, so saving it asks how many days to cover.
  final bool needsDays;

  final ReportRun? last;

  bool get hasRuns => last?.id != null;

  /// Throws [FormatException] when [body] is not a history. A row without a
  /// key and a title is left out.
  static List<HistoryEntry> listFromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['entries'] is! List) {
      throw const FormatException('report history: unexpected response');
    }
    return [
      for (final e in body['entries'] as List)
        if (e is Map<String, dynamic> &&
            e['key'] is String &&
            e['title'] is String)
          HistoryEntry._fromJson(e),
    ];
  }

  factory HistoryEntry._fromJson(Map<String, dynamic> json) {
    final last = json['last'];
    return HistoryEntry(
      key: json['key'] as String,
      title: json['title'] as String,
      description: _text(json, 'description') ?? '',
      app: _text(json, 'app'),
      lastRunAt: parseApiDateTime(_text(json, 'lastRunAt')),
      times: _number(json, 'times') ?? 1,
      canOpen: json['canOpen'] == true,
      canSave: json['canSave'] == true,
      needsDays: json['needsDays'] == true,
      last: last is Map<String, dynamic> ? ReportRun.fromJson(last) : null,
    );
  }
}

/// The runs of one entry, newest first.
class ReportRuns {
  const ReportRuns({
    required this.key,
    required this.title,
    required this.canOpen,
    required this.runs,
  });

  final String key;
  final String title;
  final bool canOpen;
  final List<ReportRun> runs;

  /// Throws [FormatException] when [body] is not a list of runs. A run without
  /// a number cannot be removed, and is left out.
  factory ReportRuns.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> ||
        body['key'] is! String ||
        body['title'] is! String ||
        body['runs'] is! List) {
      throw const FormatException('report runs: unexpected response');
    }
    return ReportRuns(
      key: body['key'] as String,
      title: body['title'] as String,
      canOpen: body['canOpen'] == true,
      runs: [
        for (final r in body['runs'] as List)
          if (r is Map<String, dynamic> && r['id'] is int)
            ReportRun.fromJson(r),
      ],
    );
  }
}
