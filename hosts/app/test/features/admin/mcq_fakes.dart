import 'package:the_strong_rope/features/admin/models/standard_mcqs.dart';
import 'package:the_strong_rope/features/admin/repositories/standard_mcqs_repository.dart';

McqText mcqText(McqLanguage language, String question, String answer) =>
    McqText(
      language: language,
      code: '${language.id.toUpperCase()}-T-1',
      topic: 'Aqaed',
      subject: 'Book',
      lesson: '1',
      name: 'One',
      questions: [
        McqQuestion(question: question, answer: answer, option1: 'other'),
      ],
      state: 'draft',
      version: 1,
    );

const mcqItem = McqItem(
  id: 7,
  code: 'T-1',
  levels: [2],
  topic: 'Aqaed',
  subject: 'Book',
  lesson: '1',
  name: 'One',
  questionCount: 1,
  states: {McqLanguage.english: 'in_use', McqLanguage.urdu: 'draft'},
);

class FakeMcqRepository implements StandardMcqsRepository {
  final calls = <String>[];
  final filters = <McqFilter>[];
  Object? refusal;
  Object? pasteRefusal;
  McqText? urdu;
  Map<String, int>? sentVersions;
  List<McqHistoryEntry> levelEntries = const [];
  McqContent? saved;
  McqPaste paste = const McqPaste(saved: false, lessons: [], faults: []);
  List<McqItem> items = const [mcqItem];
  List<McqTerm> stored = const [];
  McqReviews reviews = const McqReviews(toCheck: 0, toDraft: 0, items: []);
  McqText? gujarati;

  @override
  Future<int> assign(McqLanguage language, List<int> ids, int? token) async {
    calls.add('assign ${language.id} $ids $token');
    if (refusal case final e?) throw e;
    return ids.length;
  }

  @override
  Future<List<McqPerson>> reviewers() async => const [
    McqPerson(900201, 'Test Reviewer'),
  ];

  @override
  Future<McqReviews> myReviews() async {
    if (refusal case final e?) throw e;
    return reviews;
  }

  @override
  Future<List<McqTerm>> terms(McqLanguage language) async => [
    if (language == McqLanguage.gujarati) ...stored,
  ];

  @override
  Future<void> saveTerm(McqLanguage language, McqTerm term) async {
    calls.add('term ${language.id} ${term.kind} ${term.english} ${term.text}');
    if (refusal case final e?) throw e;
  }

  @override
  Future<McqPage> list(McqFilter filter) async {
    filters.add(filter);
    return McqPage(
      levels: const [McqLevel(2, 'Abuzar'), McqLevel(3, 'Miqdad')],
      books: const [McqBook(topic: 'Aqaed', subject: 'Book')],
      sets: items,
    );
  }

  @override
  Future<McqSet> get(int id) async => McqSet(
    id: id,
    code: 'T-1',
    levels: const [2],
    texts: [
      mcqText(McqLanguage.english, 'English question', 'English right'),
      urdu ?? mcqText(McqLanguage.urdu, 'Urdu sawal', 'Urdu jawab'),
      ?gujarati,
    ],
  );

  @override
  Future<int> create(String code, List<int> levels, McqContent content) async {
    calls.add('create $code $levels');
    saved = content;
    return 8;
  }

  @override
  Future<void> save(
    int id,
    McqLanguage language,
    int version,
    McqContent content,
  ) async {
    calls.add('save $id ${language.id} $version');
    saved = content;
  }

  @override
  Future<void> approve(int id, McqLanguage language, int version) async {
    calls.add('approve $id ${language.id} $version');
    if (refusal case final e?) throw e;
  }

  @override
  Future<void> withdraw(int id, McqLanguage language, int version) async {
    calls.add('withdraw $id ${language.id} $version');
    if (refusal case final e?) throw e;
  }

  @override
  Future<List<McqHistoryEntry>> history(int id, McqLanguage language) async => [
    ...levelEntries,
    McqHistoryEntry(
      at: DateTime.utc(2027, 1, 2, 10),
      by: 'Page Editor',
      action: 'saved',
      before: mcqText(McqLanguage.english, 'Old question', 'Old right').content,
    ),
  ];

  @override
  Future<McqPaste> pasteRows(
    McqLanguage language,
    int level,
    String text, {
    required bool preview,
    Map<String, int> versions = const {},
  }) async {
    calls.add('paste ${language.id} $level $preview');
    if (!preview) {
      sentVersions = versions;
      if (pasteRefusal case final e?) throw e;
    }
    return McqPaste(
      saved: !preview,
      lessons: paste.lessons,
      faults: paste.faults,
    );
  }
}
