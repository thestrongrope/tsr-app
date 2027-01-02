// The MCQ page (`/standard-mcqs/...`, issue 648): one lesson in up to three
// languages, edited as drafts and put in use one language at a time.
//
// Strict about the envelope, tolerant about the fields: a body that is not the
// answer throws, so the screen can say it did not work.

import '../../../core/utils/api_datetime.dart';

String _text(Object? value) => value is String ? value : '';

int _int(Object? value) => value is int ? value : 0;

List<T> _list<T>(Object? value, T Function(Map<String, dynamic>) read) => [
  if (value is List)
    for (final item in value)
      if (item is Map<String, dynamic>) read(item),
];

Map<String, dynamic> _envelope(Object? json, String key) {
  if (json is! Map<String, dynamic> || json[key] is! List) {
    throw FormatException('Not a standard MCQ answer with "$key"');
  }
  return json;
}

List<int> _numbers(Object? value) => [
  if (value is List)
    for (final item in value)
      if (item is int) item,
];

/// A language of the page, in the order the columns stand.
enum McqLanguage {
  english('en', 'English'),
  urdu('ur', 'Roman Urdu'),
  gujarati('gu', 'Gujarati');

  const McqLanguage(this.id, this.label);

  final String id;
  final String label;
}

/// A level a lesson is offered to.
class McqLevel {
  const McqLevel(this.id, this.name);

  final int id;
  final String name;
}

/// A subject with its topic, for the filters.
class McqBook {
  const McqBook({required this.topic, required this.subject});

  final String topic;
  final String subject;
}

/// Who has a language of a lesson to check.
class McqPerson {
  const McqPerson(this.token, this.name);

  final int token;
  final String name;

  static McqPerson fromJson(Map<String, dynamic> json) =>
      McqPerson(_int(json['token']), _text(json['name']));
}

/// A lesson in the list, with the state of each language that is written.
class McqItem {
  const McqItem({
    required this.id,
    required this.code,
    required this.levels,
    required this.topic,
    required this.subject,
    required this.lesson,
    required this.name,
    required this.questionCount,
    required this.states,
    this.assignees = const {},
    this.byAi = const {},
  });

  final int id;
  final String code;
  final List<int> levels;
  final String topic;
  final String subject;
  final String lesson;
  final String name;
  final int questionCount;
  final Map<McqLanguage, String> states;

  /// The translations somebody has to check.
  final Map<McqLanguage, McqPerson> assignees;

  /// The translations an AI app drafted that no person has saved since.
  final Set<McqLanguage> byAi;

  static McqItem fromJson(Map<String, dynamic> json) => McqItem(
    id: _int(json['id']),
    code: _text(json['code']),
    levels: _numbers(json['levels']),
    topic: _text(json['topic']),
    subject: _text(json['subject']),
    lesson: _text(json['lesson']),
    name: _text(json['name']),
    questionCount: _int(json['questionCount']),
    states: {
      for (final language in McqLanguage.values)
        if (json[language.id] case final String state) language: state,
    },
    assignees: {
      for (final language in McqLanguage.values)
        if (json['${language.id}Assignee']
            case final Map<String, dynamic> person)
          language: McqPerson.fromJson(person),
    },
    byAi: {
      for (final language in McqLanguage.values)
        if (json['${language.id}ByAi'] == true) language,
    },
  );
}

class McqPage {
  const McqPage({
    required this.levels,
    required this.books,
    required this.sets,
  });

  final List<McqLevel> levels;
  final List<McqBook> books;
  final List<McqItem> sets;

  static McqPage fromJson(Object? json) {
    final map = _envelope(json, 'sets');
    return McqPage(
      levels: _list(
        map['levels'],
        (l) => McqLevel(_int(l['id']), _text(l['name'])),
      ),
      books: _list(
        map['books'],
        (b) => McqBook(topic: _text(b['topic']), subject: _text(b['subject'])),
      ),
      sets: _list(map['sets'], McqItem.fromJson),
    );
  }
}

/// One question with its right answer, up to three others and their reasons.
class McqQuestion {
  const McqQuestion({
    this.question = '',
    this.answer = '',
    this.option1 = '',
    this.option2 = '',
    this.option3 = '',
    this.reason1 = '',
    this.reason2 = '',
    this.reason3 = '',
  });

  final String question;
  final String answer;
  final String option1;
  final String option2;
  final String option3;
  final String reason1;
  final String reason2;
  final String reason3;

  static McqQuestion fromJson(Map<String, dynamic> json) => McqQuestion(
    question: _text(json['question']),
    answer: _text(json['answer']),
    option1: _text(json['option1']),
    option2: _text(json['option2']),
    option3: _text(json['option3']),
    reason1: _text(json['reason1']),
    reason2: _text(json['reason2']),
    reason3: _text(json['reason3']),
  );

  Map<String, String> toJson() => {
    'question': question,
    'answer': answer,
    'option1': option1,
    'option2': option2,
    'option3': option3,
    'reason1': reason1,
    'reason2': reason2,
    'reason3': reason3,
  };
}

/// A lesson's headings and questions in one language.
class McqContent {
  const McqContent({
    this.topic = '',
    this.subject = '',
    this.lesson = '',
    this.name = '',
    this.questions = const [],
  });

  final String topic;
  final String subject;
  final String lesson;
  final String name;
  final List<McqQuestion> questions;

  static McqContent fromJson(Map<String, dynamic> json) => McqContent(
    topic: _text(json['topic']),
    subject: _text(json['subject']),
    lesson: _text(json['lesson']),
    name: _text(json['name']),
    questions: _list(json['questions'], McqQuestion.fromJson),
  );

  Map<String, Object> toJson() => {
    'topic': topic,
    'subject': subject,
    'lesson': lesson,
    'name': name,
    'questions': [for (final q in questions) q.toJson()],
  };
}

/// A stored text: its content, code, state and the version it was read with.
class McqText extends McqContent {
  const McqText({
    required this.language,
    required this.code,
    required this.state,
    required this.version,
    this.inUse = false,
    this.byAi = false,
    this.faults = const [],
    super.topic,
    super.subject,
    super.lesson,
    super.name,
    super.questions,
  });

  final McqLanguage language;
  final String code;
  final String state;
  final int version;

  /// Classes are offered this text, maybe in an older wording than this draft.
  final bool inUse;

  /// An AI app drafted it and no person has saved it since.
  final bool byAi;

  /// Why this translation cannot be put in use, in the server's words.
  final List<String> faults;

  McqContent get content => McqContent(
    topic: topic,
    subject: subject,
    lesson: lesson,
    name: name,
    questions: questions,
  );
}

class McqSet {
  const McqSet({
    required this.id,
    required this.code,
    required this.levels,
    required this.texts,
  });

  final int id;
  final String code;
  final List<int> levels;
  final List<McqText> texts;

  McqText? textOf(McqLanguage language) =>
      texts.where((t) => t.language == language).firstOrNull;

  static McqSet fromJson(Object? json) {
    final map = _envelope(json, 'texts');
    return McqSet(
      id: _int(map['id']),
      code: _text(map['code']),
      levels: _numbers(map['levels']),
      texts: [
        for (final language in McqLanguage.values)
          for (final text in _list(map['texts'], (t) => t))
            if (text['language'] == language.id) _textOf(language, text),
      ],
    );
  }

  static McqText _textOf(McqLanguage language, Map<String, dynamic> json) {
    final content = McqContent.fromJson(json);
    return McqText(
      language: language,
      code: _text(json['code']),
      state: _text(json['state']),
      version: _int(json['version']),
      inUse: json['inUse'] == true,
      byAi: json['byAi'] == true,
      faults: [
        if (json['faults'] case final List<dynamic> faults)
          for (final fault in faults)
            if (fault is String) fault,
      ],
      topic: content.topic,
      subject: content.subject,
      lesson: content.lesson,
      name: content.name,
      questions: content.questions,
    );
  }
}

/// A save or an approval, with the text before it (none for the first save).
class McqHistoryEntry {
  const McqHistoryEntry({
    required this.at,
    required this.by,
    required this.action,
    this.before,
  });

  final DateTime at;
  final String by;
  final String action;
  final McqContent? before;

  static List<McqHistoryEntry> listFromJson(Object? json) => _list(
    _envelope(json, 'history')['history'],
    (e) => McqHistoryEntry(
      at:
          parseApiDateTime(_text(e['at'])) ??
          (throw const FormatException('A history entry without its time')),
      by: _text(e['by']),
      action: _text(e['action']),
      before: switch (e['before']) {
        final Map<String, dynamic> before => McqContent.fromJson(before),
        _ => null,
      },
    ),
  );
}

/// A lesson in pasted rows, and what saving would do to it.
class McqPasted {
  const McqPasted({
    required this.code,
    required this.name,
    required this.questions,
    required this.change,
    this.version = 0,
    this.questionsNow,
    this.addsLevel,
  });

  final String code;
  final String name;
  final int questions;
  final String change;

  /// The version of the stored text, sent back by the save; 0 for none.
  final int version;

  /// How many questions the stored text has; null for none.
  final int? questionsNow;

  /// The level an existing lesson does not have yet and would get.
  final String? addsLevel;
}

class McqFault {
  const McqFault(this.row, this.fault);

  final int row;
  final String fault;
}

class McqPaste {
  const McqPaste({
    required this.saved,
    required this.lessons,
    required this.faults,
  });

  final bool saved;
  final List<McqPasted> lessons;
  final List<McqFault> faults;

  static McqPaste fromJson(Object? json) {
    final map = _envelope(json, 'lessons');
    return McqPaste(
      saved: map['saved'] == true,
      lessons: _list(
        map['lessons'],
        (l) => McqPasted(
          code: _text(l['code']),
          name: _text(l['name']),
          questions: _int(l['questions']),
          change: _text(l['change']),
          version: _int(l['version']),
          questionsNow: switch (l['questionsNow']) {
            final int now => now,
            _ => null,
          },
          addsLevel: switch (l['addsLevel']) {
            final String level => level,
            _ => null,
          },
        ),
      ),
      faults: _list(
        map['faults'],
        (f) => McqFault(_int(f['row']), _text(f['fault'])),
      ),
    );
  }
}

/// An MCQ assigned to the member that still wants them.
class McqReviewItem {
  const McqReviewItem({
    required this.setId,
    required this.language,
    required this.code,
    required this.subject,
    required this.lesson,
    required this.name,
    required this.state,
  });

  final int setId;
  final McqLanguage language;
  final String code;
  final String subject;
  final String lesson;
  final String name;

  /// `draft`, `look_again` or `missing`.
  final String state;
}

class McqReviews {
  const McqReviews({
    required this.toCheck,
    required this.toDraft,
    required this.items,
  });

  final int toCheck;

  /// Assigned, with no text to check yet.
  final int toDraft;
  final List<McqReviewItem> items;

  static McqReviews fromJson(Object? json) {
    final map = _envelope(json, 'items');
    return McqReviews(
      toCheck: _int(map['toCheck']),
      toDraft: _int(map['toDraft']),
      items: [
        for (final item in _list(map['items'], (i) => i))
          for (final language in McqLanguage.values)
            if (item['language'] == language.id)
              McqReviewItem(
                setId: _int(item['setId']),
                language: language,
                code: _text(item['code']),
                subject: _text(item['subject']),
                lesson: _text(item['lesson']),
                name: _text(item['name']),
                state: _text(item['state']),
              ),
      ],
    );
  }
}

/// An agreed name in one language; [kind] is `topic`, `subject` or `word`.
class McqTerm {
  const McqTerm(this.kind, this.english, this.text);

  final String kind;
  final String english;
  final String text;

  static List<McqTerm> listFromJson(Object? json) => _list(
    _envelope(json, 'terms')['terms'],
    (t) => McqTerm(_text(t['kind']), _text(t['english']), _text(t['text'])),
  );
}
