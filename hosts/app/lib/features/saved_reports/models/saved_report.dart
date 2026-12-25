// `GET /saved-reports/{key}` and `.../rows/{id}` (452): a report as data. The
// screen draws whatever the columns say; it knows no report by name.
//
// Strict about the envelope, tolerant about the rows, as for the other
// reports: a body that is not a report throws, so the screen offers a retry.
// A column is part of the envelope: cells are positional, so leaving one out
// would put figures under the wrong heading.

/// A kind the app does not know is written as text.
enum SavedColumnKind { text, number, percent }

class SavedColumn {
  const SavedColumn({
    required this.key,
    required this.label,
    required this.kind,
    required this.rule,
    required this.opens,
  });

  final String key;
  final String label;
  final SavedColumnKind kind;

  /// The figure's rule in one sentence; null for a column that is not a figure.
  final String? rule;

  /// Whether the figure has rows behind it.
  final bool opens;

  factory SavedColumn.fromJson(dynamic json) {
    if (json is! Map<String, dynamic> ||
        json['key'] is! String ||
        json['label'] is! String) {
      throw const FormatException('saved report: unexpected column');
    }
    return SavedColumn(
      key: json['key'] as String,
      label: json['label'] as String,
      kind:
          SavedColumnKind.values.asNameMap()[json['kind']] ??
          SavedColumnKind.text,
      rule: json['rule'] is String ? json['rule'] as String : null,
      opens: json['opens'] == true,
    );
  }

  /// `50.0` as `50`, a percent with its sign, nothing as a dash.
  String format(Object? cell) {
    if (cell == null) return '—';
    final text = cell is double && cell == cell.roundToDouble()
        ? '${cell.toInt()}'
        : '$cell';
    return kind == SavedColumnKind.percent ? '$text%' : text;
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
  });

  /// 1 gents, 2 ladies.
  final int gender;
  final List<int> genderChoices;
  final String? level;
  final List<String> levelChoices;
  final String? search;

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

class SavedRow {
  const SavedRow({required this.id, required this.cells});

  final int id;
  final List<Object?> cells;
}

class SavedReport {
  const SavedReport({
    required this.title,
    required this.scopeNote,
    required this.filters,
    required this.columns,
    required this.rows,
  });

  final String title;
  final String scopeNote;
  final SavedFilters filters;
  final List<SavedColumn> columns;
  final List<SavedRow> rows;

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
      filters: SavedFilters.fromJson(body['filters']),
      columns: columns,
      rows: [
        for (final r in body['rows'] as List)
          if (r is Map<String, dynamic> && r['id'] is int && r['cells'] is List)
            SavedRow(
              id: r['id'] as int,
              cells: _cells(r['cells'] as List, columns.length),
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
