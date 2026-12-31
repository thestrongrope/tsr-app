// `GET /saved-reports` (504): the saved reports the server names for this
// reader, by group and in order.

import '../../../core/utils/api_datetime.dart';

/// The ways of drawing a report this app knows. A report drawn another way
/// needs a newer app and is left out.
const _knownLayouts = {'table', 'weeks'};

/// One report of the list.
class SavedReportEntry {
  const SavedReportEntry({
    required this.key,
    required this.title,
    required this.description,
    this.shortName,
    this.madeWith,
    this.mine = false,
    this.lastRunAt,
    this.times = 0,
  });

  final String key;
  final String title;
  final String description;

  /// The name its maker repeats it by (535).
  final String? shortName;

  /// The AI app its maker made it through; sent to the maker only.
  final String? madeWith;

  /// Whether the reader made it.
  final bool mine;

  /// When the reader last ran their own report, and how often (621).
  final DateTime? lastRunAt;
  final int times;
}

/// Reports the server lists together under one heading.
class SavedReportGroup {
  const SavedReportGroup({required this.title, required this.reports});

  final String title;
  final List<SavedReportEntry> reports;

  /// Throws [FormatException] when [body] is not a list of reports. A group
  /// with nothing this app can draw is left out.
  static List<SavedReportGroup> listFromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['groups'] is! List) {
      throw const FormatException('saved report list: unexpected response');
    }
    final groups = [
      for (final g in body['groups'] as List) SavedReportGroup._fromJson(g),
    ];
    return [
      for (final g in groups)
        if (g.reports.isNotEmpty) g,
    ];
  }

  factory SavedReportGroup._fromJson(dynamic json) {
    if (json is! Map<String, dynamic> ||
        json['title'] is! String ||
        json['reports'] is! List) {
      throw const FormatException('saved report list: unexpected group');
    }
    return SavedReportGroup(
      title: json['title'] as String,
      reports: [
        for (final r in json['reports'] as List)
          if (r is Map<String, dynamic> &&
              r['key'] is String &&
              r['title'] is String &&
              _knownLayouts.contains(r['layout']))
            SavedReportEntry(
              key: r['key'] as String,
              title: r['title'] as String,
              description: r['description'] is String
                  ? r['description'] as String
                  : '',
              shortName: r['shortName'] is String
                  ? r['shortName'] as String
                  : null,
              madeWith: r['madeWith'] is String
                  ? r['madeWith'] as String
                  : null,
              mine: r['mine'] == true,
              lastRunAt: r['lastRunAt'] is String
                  ? parseApiDateTime(r['lastRunAt'] as String)
                  : null,
              times: r['times'] is int ? r['times'] as int : 0,
            ),
      ],
    );
  }
}
