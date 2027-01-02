import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:the_strong_rope/features/admin/models/standard_mcqs.dart';
import 'package:the_strong_rope/features/admin/widgets/mcq_words.dart';

void main() {
  test('a lesson reads its texts by language, and says its state', () {
    final set = McqSet.fromJson({
      'id': 1,
      'code': 'T-1',
      'levels': [3, 4],
      'texts': [
        {
          'language': 'en',
          'code': 'EN-T-1',
          'topic': 'Aqaed',
          'questions': [
            {'question': 'Q', 'answer': 'A', 'option1': 'b'},
          ],
          'state': 'in_use',
          'version': 2,
        },
      ],
    });

    expect(set.textOf(McqLanguage.english)!.questions.single.answer, 'A');
    expect(set.textOf(McqLanguage.gujarati), isNull);
    expect(mcqStateLabel('in_use'), 'In use');
    expect(mcqStateLabel(null), 'Not written');
  });

  test('a body that is not the answer throws', () {
    expect(() => McqPage.fromJson([]), throwsFormatException);
    expect(() => McqSet.fromJson({'detail': 'x'}), throwsFormatException);
  });

  test('the reading direction follows each text', () {
    expect(directionOf('What does this verse say?'), TextDirection.ltr);
    expect(
      directionOf('بِسْمِ اللّٰهِ الرَّحْمٰنِ الرَّحِيْمِ'),
      TextDirection.rtl,
    );
    expect(directionOf('પ્રશ્ન'), TextDirection.ltr);
  });

  test('a sentence around a verse keeps the direction of its own words', () {
    for (final text in [
      'What does قُلْ هُوَ اللَّهُ أَحَدٌ teach us?',
      'قُلْ هُوَ اللَّهُ أَحَدٌ hamein kya sikhata hai?',
      'قُلْ هُوَ اللَّهُ أَحَدٌ આપણને શું શીખવે છે?',
    ]) {
      expect(directionOf(text), TextDirection.ltr, reason: text);
    }
  });
}
