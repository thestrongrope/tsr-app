import 'package:intl/intl.dart';

import '../../../core/utils/api_datetime.dart';

// `GET /saved-reports/{key}` and `.../rows/{id}` (452): a report as data. The
// screen draws whatever the columns say; it knows no report by name.
//
// Strict about the envelope, tolerant about the rows, as for the other
// reports: a body that is not a report throws, so the screen offers a retry.
// A column is part of the envelope: cells are positional, so leaving one out
// would put figures under the wrong heading.

/// A kind the app does not know is written as text.
enum SavedColumnKind { text, number, percent, date, week }

class SavedColumn {
  const SavedColumn({
    required this.key,
    required this.label,
    required this.kind,
    required this.rule,
    required this.opens,
    this.from = '',
    this.to = '',
  });

  final String key;
  final String label;
  final SavedColumnKind kind;

  /// The figure's rule in one sentence; null for a column that is not a figure.
  final String? rule;

  /// Whether the figure has rows behind it.
  final bool opens;

  /// The days of a week column, `YYYY-MM-DD`; empty for the others.
  final String from;
  final String to;

  factory SavedColumn.fromJson(dynamic json) {
    if (json is! Map<String, dynamic> ||
        json['key'] is! String ||
        json['label'] is! String) {
      throw const FormatException('saved report: unexpected column');
    }
    if (json['kind'] == SavedColumnKind.week.name &&
        (json['from'] is! String || json['to'] is! String)) {
      throw const FormatException('saved report: a week without its days');
    }
    return SavedColumn(
      key: json['key'] as String,
      label: json['label'] as String,
      kind:
          SavedColumnKind.values.asNameMap()[json['kind']] ??
          SavedColumnKind.text,
      rule: json['rule'] is String ? json['rule'] as String : null,
      opens: json['opens'] == true,
      from: json['from'] is String ? json['from'] as String : '',
      to: json['to'] is String ? json['to'] as String : '',
    );
  }

  /// `50.0` as `50`, a percent with its sign, a date in words, nothing as a
  /// dash.
  String format(Object? cell) {
    if (cell == null) return '—';
    if (kind == SavedColumnKind.date) return formatSavedDay('$cell');
    final text = cell is double && cell == cell.roundToDouble()
        ? '${cell.toInt()}'
        : '$cell';
    return kind == SavedColumnKind.percent ? '$text%' : text;
  }
}

/// As the server reads it: 2 is ladies, anything else gents.
String savedGenderName(int gender) => gender == 2 ? 'Ladies' : 'Gents';

/// A day of a saved report as "3 Dec 2026"; one that cannot be read is left
/// as sent. With the year: a period may run across New Year.
String formatSavedDay(String value) {
  final day = parseApiDay(value);
  return day == null ? value : DateFormat('d MMM y').format(day);
}

/// The country or city filter: the one in force and the choices. An answer
/// without it has neither.
class SavedChoice {
  const SavedChoice({this.value, this.choices = const []});

  final String? value;
  final List<String> choices;

  factory SavedChoice.fromJson(dynamic json) {
    if (json == null) return const SavedChoice();
    if (json is! Map<String, dynamic> || json['choices'] is! List) {
      throw const FormatException('saved report: unexpected place filter');
    }
    return SavedChoice(
      value: json['value'] is String ? json['value'] as String : null,
      choices: [...(json['choices'] as List).whereType<String>()],
    );
  }
}

/// The period in force, `YYYY-MM-DD`. A fixed one cannot be changed.
class SavedPeriod {
  const SavedPeriod({
    required this.from,
    required this.to,
    required this.canChange,
  });

  final String from;
  final String to;
  final bool canChange;

  static SavedPeriod? fromJson(dynamic json) {
    if (json == null) return null;
    if (json is! Map<String, dynamic> ||
        json['from'] is! String ||
        json['to'] is! String ||
        json['canChange'] is! bool) {
      throw const FormatException('saved report: unexpected period');
    }
    return SavedPeriod(
      from: json['from'] as String,
      to: json['to'] as String,
      canChange: json['canChange'] as bool,
    );
  }
}

/// The filters the server answered for, and the choices it offers.
class SavedFilters {
  const SavedFilters({
    required this.gender,
    required this.genderChoices,
    required this.level,
    required this.levelChoices,
    required this.search,
    this.country = const SavedChoice(),
    this.city = const SavedChoice(),
    this.period,
  });

  /// 1 gents, 2 ladies.
  final int gender;
  final List<int> genderChoices;
  final String? level;
  final List<String> levelChoices;
  final String? search;
  final SavedChoice country;
  final SavedChoice city;

  /// Null for a report without a period.
  final SavedPeriod? period;

  factory SavedFilters.fromJson(dynamic json) {
    if (json is! Map<String, dynamic>) {
      throw const FormatException('saved report: no filters');
    }
    final gender = json['gender'];
    final level = json['level'];
    if (gender is! Map<String, dynamic> ||
        gender['value'] is! int ||
        gender['choices'] is! List ||
        level is! Map<String, dynamic> ||
        level['choices'] is! List) {
      throw const FormatException('saved report: unexpected filters');
    }
    return SavedFilters(
      gender: gender['value'] as int,
      genderChoices: [...(gender['choices'] as List).whereType<int>()],
      level: level['value'] is String ? level['value'] as String : null,
      levelChoices: [...(level['choices'] as List).whereType<String>()],
      search: json['search'] is String ? json['search'] as String : null,
      country: SavedChoice.fromJson(json['country']),
      city: SavedChoice.fromJson(json['city']),
      period: SavedPeriod.fromJson(json['period']),
    );
  }
}

/// One cell per column: a short row is padded, a long one cut.
List<Object?> _cells(List<dynamic> cells, int columns) => [
  for (var i = 0; i < columns; i++)
    i < cells.length && (cells[i] is String || cells[i] is num)
        ? cells[i] as Object
        : null,
];

/// Whether the row's teacher can be written to, and who last opened this
/// report's message for the class (458). Never a number.
class SavedRowMessage {
  const SavedRowMessage({required this.canOpen, this.openedBy, this.openedAt});

  final bool canOpen;
  final String? openedBy;
  final String? openedAt;

  static SavedRowMessage? fromJson(dynamic json) {
    if (json is! Map<String, dynamic>) return null;
    return SavedRowMessage(
      canOpen: json['canOpen'] == true,
      openedBy: json['openedBy'] is String ? json['openedBy'] as String : null,
      openedAt: json['openedAt'] is String ? json['openedAt'] as String : null,
    );
  }
}

/// The message for one class: its text and, once opened, the number to open it
/// to. The number is used for the link and never shown, logged or stored.
class SavedMessage {
  const SavedMessage({required this.text, this.number});

  final String text;
  final String? number;

  /// Throws [FormatException] when [body] is not a message.
  factory SavedMessage.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['text'] is! String) {
      // Without the body: it may hold the number.
      throw const FormatException('saved report message: unexpected response');
    }
    return SavedMessage(
      text: body['text'] as String,
      number: body['number'] is String ? body['number'] as String : null,
    );
  }
}

class SavedRow {
  const SavedRow({required this.id, required this.cells, this.message});

  final int id;
  final List<Object?> cells;

  /// Null for a report without a message.
  final SavedRowMessage? message;
}

/// What the reader may do with a report someone made (526).
class SavedMade {
  const SavedMade({
    required this.shared,
    required this.canChange,
    required this.canRemove,
  });

  final bool shared;

  /// Change it, and share it.
  final bool canChange;

  /// Delete it, and stop sharing it.
  final bool canRemove;

  static SavedMade? fromJson(dynamic json) => json is! Map<String, dynamic>
      ? null
      : SavedMade(
          shared: json['shared'] == true,
          canChange: json['canChange'] == true,
          canRemove: json['canRemove'] == true,
        );
}

class SavedReport {
  const SavedReport({
    required this.title,
    required this.scopeNote,
    required this.filters,
    required this.columns,
    required this.rows,
    this.description = '',
    this.made,
    this.canCopy = false,
  });

  final String title;
  final String description;
  final String scopeNote;
  final SavedFilters filters;
  final List<SavedColumn> columns;
  final List<SavedRow> rows;

  /// Null for a ready-made report.
  final SavedMade? made;

  /// Whether the reader may start a report of their own from it.
  final bool canCopy;

  /// Whether it is drawn week by week: it has a column for each week.
  bool get byWeeks => columns.any((c) => c.kind == SavedColumnKind.week);

  /// Throws [FormatException] when [body] is not a report.
  factory SavedReport.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> ||
        body['title'] is! String ||
        body['scopeNote'] is! String ||
        body['columns'] is! List ||
        body['rows'] is! List) {
      throw const FormatException('saved report: unexpected response');
    }
    final columns = [
      for (final c in body['columns'] as List) SavedColumn.fromJson(c),
    ];
    return SavedReport(
      title: body['title'] as String,
      scopeNote: body['scopeNote'] as String,
      description: body['description'] is String
          ? body['description'] as String
          : '',
      made: SavedMade.fromJson(body['made']),
      canCopy: body['canCopy'] == true,
      filters: SavedFilters.fromJson(body['filters']),
      columns: columns,
      rows: [
        for (final r in body['rows'] as List)
          if (r is Map<String, dynamic> && r['id'] is int && r['cells'] is List)
            SavedRow(
              id: r['id'] as int,
              cells: _cells(r['cells'] as List, columns.length),
              message: SavedRowMessage.fromJson(r['message']),
            ),
      ],
    );
  }
}

/// The rows behind one figure.
class SavedRows {
  const SavedRows({
    required this.title,
    required this.figure,
    required this.columns,
    required this.rows,
  });

  final String title;
  final String figure;
  final List<SavedColumn> columns;
  final List<List<Object?>> rows;

  /// Throws [FormatException] when [body] is not a figure's rows.
  factory SavedRows.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> ||
        body['title'] is! String ||
        body['figure'] is! String ||
        body['columns'] is! List ||
        body['rows'] is! List) {
      throw const FormatException('saved report rows: unexpected response');
    }
    final columns = [
      for (final c in body['columns'] as List) SavedColumn.fromJson(c),
    ];
    return SavedRows(
      title: body['title'] as String,
      figure: body['figure'] as String,
      columns: columns,
      rows: [
        for (final r in body['rows'] as List)
          if (r is Map<String, dynamic> && r['cells'] is List)
            _cells(r['cells'] as List, columns.length),
      ],
    );
  }
}
