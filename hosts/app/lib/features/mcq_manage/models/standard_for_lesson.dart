import 'mcq_manage.dart';

/// The class form's subjects in its order, with Quran, which has no box of its
/// own, right after Arabic.
const _formOrder = ['arabic', 'quran', 'aqaed', 'ahkam', 'akhlaq', 'other'];

/// The standard MCQs in the order that suits the lesson just recorded: those of
/// the subjects in [taught] first, the book the class last added from leading
/// its subject, then the others as they were. The ones the class already has
/// are left out unless [showAll].
List<McqStandardTopic> standardForLesson(
  McqStandardResponse data,
  Set<String> taught, {
  bool showAll = false,
}) {
  final topics = showAll ? data.topics : _notCopied(data.topics);
  final subjects = {...taught, if (taught.contains('arabic')) 'quran'};
  final first = <McqStandardTopic>[
    for (final subject in _formOrder)
      if (subjects.contains(subject))
        ..._lastBookFirst(
          topics.where((t) => t.formSubject == subject),
          data.lastBook,
        ),
  ];
  return [...first, ...topics.where((t) => !subjects.contains(t.formSubject))];
}

List<McqStandardTopic> _notCopied(List<McqStandardTopic> topics) => [
  for (final topic in topics)
    if (topic.subjects.any((s) => s.quizzes.any((q) => !q.copied)))
      McqStandardTopic(
        topic: topic.topic,
        formSubject: topic.formSubject,
        subjects: [
          for (final subject in topic.subjects)
            if (subject.quizzes.any((q) => !q.copied))
              McqStandardSubject(
                subject: subject.subject,
                quizzes: [...subject.quizzes.where((q) => !q.copied)],
              ),
        ],
      ),
];

List<McqStandardTopic> _lastBookFirst(
  Iterable<McqStandardTopic> topics,
  McqBook? book,
) => [
  for (final topic in topics)
    if (topic.topic == book?.topic)
      McqStandardTopic(
        topic: topic.topic,
        formSubject: topic.formSubject,
        subjects: [
          ...topic.subjects.where((s) => s.subject == book?.subject),
          ...topic.subjects.where((s) => s.subject != book?.subject),
        ],
      ),
  ...topics.where((t) => t.topic != book?.topic),
];
