/// A class of the member's with conduction forms not filed in the last 15
/// days, from `GET /me/pending-forms`. The server decides what is pending.
class PendingClassForms {
  const PendingClassForms({
    required this.classId,
    required this.code,
    required this.levelName,
    required this.formsPending,
  });

  factory PendingClassForms.fromJson(Map<String, dynamic> json) =>
      PendingClassForms(
        classId: json['classId'] as int,
        code: json['code'] as String,
        levelName: json['levelName'] as String,
        formsPending: json['formsPending'] as int,
      );

  final int classId;
  final String code;
  final String levelName;
  final int formsPending;
}
