// `GET /admin/classes/missing-details` (issue 389): the active classes that have
// no start date, language or city, and which of the three each lacks.
//
// Strict about the envelope, tolerant about the rows, as for the deactivated
// classes: a body that is not this answer throws, so the screen offers a retry.

/// The name the server gives a missing detail, in words; the name as sent for
/// one this app does not know.
String missingDetailLabel(String name) => switch (name) {
  'startDate' => 'Start date',
  'language' => 'Language',
  'city' => 'City',
  _ => name,
};

String _text(Object? value) => value is String ? value : '';

/// An active class with at least one missing detail.
class MissingDetailsClass {
  const MissingDetailsClass({
    required this.id,
    required this.code,
    required this.name,
    required this.level,
    required this.teacher,
    required this.missing,
  });

  final int id;
  final String code;
  final String name;
  final String level;
  final String teacher;

  /// What the class lacks: `startDate`, `language`, `city`.
  final List<String> missing;

  /// "Level · Teacher": what is known about the class, in order.
  String get summary => [level, teacher].where((p) => p.isNotEmpty).join(' · ');

  factory MissingDetailsClass.fromJson(Map<String, dynamic> json) =>
      MissingDetailsClass(
        id: (json['id'] as num?)?.toInt() ?? 0,
        code: _text(json['code']),
        name: _text(json['name']),
        level: _text(json['level']),
        teacher: _text(json['teacher']),
        missing: [
          if (json['missing'] is List)
            for (final m in json['missing'] as List)
              if (m is String) m,
        ],
      );

  /// Throws [FormatException] when [body] is not this answer.
  static List<MissingDetailsClass> listFromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['classes'] is! List) {
      throw const FormatException(
        'classes missing details: unexpected response',
      );
    }
    return [
      for (final r in body['classes'] as List)
        if (r is Map<String, dynamic>) MissingDetailsClass.fromJson(r),
    ];
  }
}
