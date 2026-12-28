// A report being made (526): what the form offers and what was chosen. The
// server decides what a definition means and refuses what it does not know.

/// A column or a condition the form offers, with its rule in one sentence.
class ReportFigure {
  const ReportFigure({
    required this.key,
    required this.label,
    this.percent = false,
    this.rule,
  });

  final String key;
  final String label;
  final bool percent;
  final String? rule;

  factory ReportFigure._fromJson(dynamic json) {
    if (json is! Map<String, dynamic> ||
        json['key'] is! String ||
        json['label'] is! String) {
      throw const FormatException('report figures: unexpected figure');
    }
    return ReportFigure(
      key: json['key'] as String,
      label: json['label'] as String,
      percent: json['kind'] == 'percent',
      rule: json['rule'] is String ? json['rule'] as String : null,
    );
  }
}

/// `GET /saved-reports/figures`: everything a report can be made of.
class ReportFigures {
  const ReportFigures({
    required this.fields,
    required this.groups,
    required this.groupings,
    required this.places,
    required this.days,
  });

  /// The facts of a class: its code, level, teacher and place.
  final List<ReportFigure> fields;
  final List<({String title, List<ReportFigure> figures})> groups;

  /// The keys of [fields] that rows can be grouped by, and those that a
  /// condition can name.
  final List<String> groupings;
  final List<String> places;
  final List<int> days;

  Iterable<ReportFigure> get figures => groups.expand((g) => g.figures);

  /// The label of any key; the key itself for one there no longer is.
  String labelOf(String key) {
    if (key == 'classes') return 'Classes';
    for (final f in fields.followedBy(figures)) {
      if (f.key == key) return f.label;
    }
    return key;
  }

  bool isPercent(String key) => figures.any((f) => f.key == key && f.percent);

  bool isField(String key) => fields.any((f) => f.key == key);

  /// Throws [FormatException] when [body] is not the figures.
  factory ReportFigures.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> ||
        body['fields'] is! List ||
        body['groups'] is! List ||
        body['groupings'] is! List ||
        body['places'] is! List ||
        body['days'] is! List) {
      throw const FormatException('report figures: unexpected response');
    }
    return ReportFigures(
      fields: [
        for (final f in body['fields'] as List) ReportFigure._fromJson(f),
      ],
      groups: [
        for (final g in body['groups'] as List)
          if (g is Map<String, dynamic> &&
              g['title'] is String &&
              g['figures'] is List)
            (
              title: g['title'] as String,
              figures: [
                for (final f in g['figures'] as List) ReportFigure._fromJson(f),
              ],
            ),
      ],
      groupings: [...(body['groupings'] as List).whereType<String>()],
      places: [...(body['places'] as List).whereType<String>()],
      days: [...(body['days'] as List).whereType<int>()],
    );
  }
}

/// How a figure is compared, in the server's words and the reader's.
const reportComparisons = {
  'atLeast': 'at least',
  'atMost': 'at most',
  'equal': 'equal to',
};

/// One condition: a figure with a number, or a place with [values].
class ReportCondition {
  const ReportCondition.figure(this.field, this.comparison, num this.value)
    : values = const [];

  const ReportCondition.place(this.field, this.values)
    : comparison = 'oneOf',
      value = null;

  final String field;
  final String comparison;
  final num? value;
  final List<String> values;

  bool get isPlace => value == null;

  Map<String, dynamic> toJson() => {
    'field': field,
    'is': comparison,
    if (isPlace) 'values': values else 'value': value,
  };

  String inWords(ReportFigures of) => isPlace
      ? '${of.labelOf(field)} is ${values.join(' or ')}'
      : '${of.labelOf(field)} ${reportComparisons[comparison]} '
            '$value${of.isPercent(field) ? '%' : ''}';
}

/// What has been chosen so far.
class ReportDraft {
  const ReportDraft({
    this.title = '',
    this.columns = const ['class', 'level', 'teacher'],
    this.conditions = const [],
    this.groupBy,
    this.orderBy,
    this.descending = false,
    this.gender,
    this.days = 28,
  });

  final String title;

  /// Keys, in the order to show them.
  final List<String> columns;
  final List<ReportCondition> conditions;

  /// Null for a row a class.
  final String? groupBy;

  /// Null for the class order.
  final String? orderBy;
  final bool descending;
  final int? gender;
  final int days;

  /// The columns that count: a row about several classes has no class facts.
  List<String> shown(ReportFigures of) => groupBy == null
      ? columns
      : [
          for (final key in columns)
            if (!of.isField(key)) key,
        ];

  /// What the rows can be ordered by.
  List<String> orders(ReportFigures of) =>
      groupBy == null ? columns : [groupBy!, 'classes', ...shown(of)];

  /// The number of classes is a figure of a group only.
  List<ReportCondition> conditionsInForce() => [
    for (final c in conditions)
      if (groupBy != null || c.field != 'classes') c,
  ];

  ReportDraft copyWith({
    String? title,
    List<String>? columns,
    List<ReportCondition>? conditions,
    String? Function()? groupBy,
    String? Function()? orderBy,
    bool? descending,
    int? gender,
    int? days,
  }) => ReportDraft(
    title: title ?? this.title,
    columns: columns ?? this.columns,
    conditions: conditions ?? this.conditions,
    groupBy: groupBy == null ? this.groupBy : groupBy(),
    orderBy: orderBy == null ? this.orderBy : orderBy(),
    descending: descending ?? this.descending,
    gender: gender ?? this.gender,
    days: days ?? this.days,
  );

  Map<String, dynamic> toJson(ReportFigures of) => {
    'title': title.trim(),
    'columns': shown(of),
    'conditions': [for (final c in conditionsInForce()) c.toJson()],
    'groupBy': groupBy,
    'orderBy': orders(of).contains(orderBy) ? orderBy : null,
    'descending': descending,
    'gender': gender,
    'days': days,
  };

  /// `GET /saved-reports/{key}/definition`. Throws [FormatException] when
  /// [body] is not one, or has a condition this app cannot show: leaving it
  /// out would change the report without a word.
  factory ReportDraft.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['title'] is! String) {
      throw const FormatException('report definition: unexpected response');
    }
    final definition = body['definition'];
    if (definition is! Map<String, dynamic> || definition['columns'] is! List) {
      throw const FormatException('report definition: unexpected definition');
    }
    final conditions = definition['conditions'];
    return ReportDraft(
      title: body['title'] as String,
      columns: [...(definition['columns'] as List).whereType<String>()],
      conditions: [
        for (final c in conditions is List ? conditions : const [])
          _conditionOf(c),
      ],
      groupBy: definition['groupBy'] as String?,
      orderBy: definition['orderBy'] as String?,
      descending: definition['descending'] == true,
      gender: definition['gender'] as int?,
      days: definition['days'] as int? ?? 28,
    );
  }

  static ReportCondition _conditionOf(dynamic json) {
    if (json is Map<String, dynamic> && json['field'] is String) {
      final field = json['field'] as String;
      final value = json['value'];
      final values = json['values'];
      if (json['is'] == 'oneOf' && values is List) {
        return ReportCondition.place(field, [...values.whereType<String>()]);
      }
      if (value is num && reportComparisons.containsKey(json['is'])) {
        return ReportCondition.figure(field, json['is'] as String, value);
      }
    }
    throw const FormatException('report definition: unexpected condition');
  }
}
