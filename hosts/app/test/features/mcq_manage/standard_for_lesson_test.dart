import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/mcq_manage/models/mcq_manage.dart';
import 'package:the_strong_rope/features/mcq_manage/models/standard_for_lesson.dart';

var _id = 0;

Map<String, dynamic> _topic(
  String topic,
  String? formSubject,
  List<String> books, {
  bool copied = false,
}) => {
  'topic': topic,
  'formSubject': formSubject,
  'subjects': [
    for (final book in books)
      {
        'subject': book,
        'quizzes': [
          {
            'id': ++_id,
            'code': 'S$_id',
            'topic': topic,
            'subject': book,
            'lesson': 'L',
            'name': 'N',
            'questionCount': 1,
            'copied': copied,
          },
        ],
      },
  ],
};

McqStandardResponse _response(
  List<Map<String, dynamic>> topics, {
  Map<String, dynamic>? lastBook,
}) => McqStandardResponse.fromJson({
  'class': {'code': 'MK5', 'languageId': 1},
  'topics': topics,
  'lastBook': lastBook,
});

List<String> _names(List<McqStandardTopic> topics) => [
  for (final t in topics)
    for (final s in t.subjects) '${t.topic}/${s.subject}',
];

void main() {
  test('TC-MCQFORM-R7-01 the ticked subjects come first in the form\'s order, '
      'Quran right after Arabic, then the others as they were', () {
    final data = _response([
      _topic('Aqaed', 'aqaed', ['A']),
      _topic('Farsi', 'other', ['F']),
      _topic('Ahkam', 'ahkam', ['H']),
      _topic('Quran', 'quran', ['Q']),
      _topic('Arabic', 'arabic', ['R']),
    ]);

    expect(_names(standardForLesson(data, {'ahkam', 'arabic'})), [
      'Arabic/R',
      'Quran/Q',
      'Ahkam/H',
      'Aqaed/A',
      'Farsi/F',
    ]);
  });

  test('without Arabic, Quran keeps its place', () {
    final data = _response([
      _topic('Aqaed', 'aqaed', ['A']),
      _topic('Quran', 'quran', ['Q']),
      _topic('Ahkam', 'ahkam', ['H']),
    ]);

    expect(_names(standardForLesson(data, {'ahkam'})), [
      'Ahkam/H',
      'Aqaed/A',
      'Quran/Q',
    ]);
  });

  test(
    'TC-MCQFORM-R8-01 the book last added from comes first in its subject',
    () {
      final data = _response(
        [
          _topic('Farsi', 'other', ['F']),
          _topic('Urdu', 'other', ['U1', 'U2', 'U3']),
          _topic('Aqaed', 'aqaed', ['A1', 'A2']),
        ],
        lastBook: {'topic': 'Urdu', 'subject': 'U3'},
      );

      expect(_names(standardForLesson(data, {'other'})), [
        'Urdu/U3',
        'Urdu/U1',
        'Urdu/U2',
        'Farsi/F',
        'Aqaed/A1',
        'Aqaed/A2',
      ]);
    },
  );

  test('TC-MCQFORM-R9-01 the ones the class has are left out, unless all are '
      'asked for', () {
    final data = _response([
      _topic('Aqaed', 'aqaed', ['A'], copied: true),
      _topic('Ahkam', 'ahkam', ['H']),
    ]);

    expect(_names(standardForLesson(data, {'aqaed'})), ['Ahkam/H']);
    expect(_names(standardForLesson(data, {'aqaed'}, showAll: true)), [
      'Aqaed/A',
      'Ahkam/H',
    ]);
  });

  test('a server without the new facts, or an unknown subject, changes no '
      'order', () {
    final data = McqStandardResponse.fromJson({
      'topics': [
        _topic('Aqaed', null, ['A'])..remove('formSubject'),
        _topic('Ahkam', null, ['H']),
      ],
    });

    expect(_names(standardForLesson(data, {'ahkam', 'akhlaq'})), [
      'Aqaed/A',
      'Ahkam/H',
    ]);
  });
}
