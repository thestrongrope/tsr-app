import '../../../core/utils/api_datetime.dart';

/// A class of the member's with conduction forms not filed in the last 4
/// weeks, from `GET /me/pending-forms`. The server decides what is pending.
class PendingClassForms {
  const PendingClassForms({
    required this.classId,
    required this.code,
    required this.levelName,
    required this.formsPending,
    this.dates = const [],
  });

  factory PendingClassForms.fromJson(Map<String, dynamic> json) =>
      PendingClassForms(
        classId: json['classId'] as int,
        code: json['code'] as String,
        levelName: json['levelName'] as String,
        formsPending: json['formsPending'] as int,
        dates: parseApiDays(json['dates']),
      );

  final int classId;
  final String code;
  final String levelName;
  final int formsPending;

  /// The class dates with no form, oldest first.
  final List<DateTime> dates;
}
