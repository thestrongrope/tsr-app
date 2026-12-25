import 'unplaced_registrations.dart';

// `GET /reports/registrations/removed` (issue 391): the people removed from a
// class who are in no active class. Strict about the envelope, tolerant about
// the rows, as for the waiting list.

/// One class a person was removed from. Null is what was not recorded.
class ClassLeft {
  const ClassLeft({
    this.classCode,
    this.teacherName,
    this.joinedOn,
    this.leftOn = '',
    this.days,
    this.reason,
  });

  final String? classCode;
  final String? teacherName;

  /// `YYYY-MM-DD`.
  final String? joinedOn;
  final String leftOn;
  final int? days;
  final String? reason;

  String get heading =>
      'Left ${classCode ?? 'Unknown class'} · '
      '${teacherName ?? 'No teacher on record'}';

  String get dates => 'Joined ${joinedOn ?? 'Unknown'} · Left $leftOn';

  String get timeInClass {
    final count = days;
    if (count == null) return 'Time in class: Unknown';
    return 'Time in class: $count ${count == 1 ? 'day' : 'days'}';
  }

  String get why => 'Reason: ${reason ?? 'Not recorded'}';

  factory ClassLeft.fromJson(Map<String, dynamic> json) => ClassLeft(
    classCode: json['classCode'] as String?,
    teacherName: json['teacherName'] as String?,
    joinedOn: json['joinedOn'] as String?,
    leftOn: json['leftOn'] as String? ?? '',
    days: (json['days'] as num?)?.toInt(),
    reason: json['reason'] as String?,
  );
}

class RemovedPerson {
  const RemovedPerson({
    required this.details,
    required this.left,
    required this.earlier,
  });

  /// The person and what their registration form said; empty without a form.
  final Registrant details;

  /// The class left last.
  final ClassLeft left;

  /// The classes left before it, latest first.
  final List<ClassLeft> earlier;

  factory RemovedPerson.fromJson(Map<String, dynamic> json) => RemovedPerson(
    details: Registrant.fromJson(json),
    left: ClassLeft.fromJson(json),
    earlier: [
      for (final c in json['earlierClasses'] as List? ?? const [])
        if (c is Map<String, dynamic>) ClassLeft.fromJson(c),
    ],
  );
}

class RemovedRegistrations {
  const RemovedRegistrations({
    required this.gender,
    required this.people,
    required this.complete,
  });

  /// 1 gents, 2 ladies: the gender the server answered for.
  final int gender;

  /// Latest to leave first.
  final List<RemovedPerson> people;

  /// False when the server left older ones out.
  final bool complete;

  /// Throws [FormatException] when [body] is not this report.
  factory RemovedRegistrations.fromJson(dynamic body) {
    if (body is! Map<String, dynamic> || body['people'] is! List) {
      throw const FormatException('removed registrations: unexpected response');
    }
    return RemovedRegistrations(
      gender: (body['gender'] as num?)?.toInt() ?? 1,
      people: [
        for (final p in body['people'] as List)
          if (p is Map<String, dynamic>) RemovedPerson.fromJson(p),
      ],
      complete: body['complete'] as bool? ?? true,
    );
  }
}
