import 'pending_class_forms.dart';

/// An MCQ published in the last 7 days in a class of the member's that some
/// current students have not attempted, from `GET /me/pending-forms`.
class PendingMcq {
  const PendingMcq({
    required this.classId,
    required this.code,
    required this.quizId,
    required this.name,
    required this.notAttempted,
  });

  factory PendingMcq.fromJson(Map<String, dynamic> json) => PendingMcq(
    classId: json['classId'] as int,
    code: json['code'] as String,
    quizId: json['quizId'] as int,
    name: json['name'] as String,
    notAttempted: json['notAttempted'] as int,
  );

  final int classId;
  final String code;
  final int quizId;
  final String name;
  final int notAttempted;
}

/// What `GET /me/pending-forms` answers: the forms pending and the MCQs not
/// attempted. An older API has no `mcqs` list; that reads as none.
class PendingReminders {
  const PendingReminders({required this.forms, required this.mcqs});

  factory PendingReminders.fromJson(Map<String, dynamic> json) =>
      PendingReminders(
        forms: (json['items'] as List<dynamic>)
            .map((i) => PendingClassForms.fromJson(i as Map<String, dynamic>))
            .toList(),
        mcqs: ((json['mcqs'] as List<dynamic>?) ?? const <dynamic>[])
            .map((i) => PendingMcq.fromJson(i as Map<String, dynamic>))
            .toList(),
      );

  static const none = PendingReminders(forms: [], mcqs: []);

  final List<PendingClassForms> forms;
  final List<PendingMcq> mcqs;

  bool get isEmpty => forms.isEmpty && mcqs.isEmpty;
}
