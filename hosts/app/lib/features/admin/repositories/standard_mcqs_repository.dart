import '../../../core/constants/app_constants.dart';
import '../../../core/network/api_client.dart';
import '../models/standard_mcqs.dart';

/// What the list of the MCQ page is narrowed to.
typedef McqFilter = ({
  int? level,
  String topic,
  String subject,
  String search,
  McqLanguage? language,
  String state,
  int? assignee,
});

/// API calls behind the MCQ page. The server checks `standard-mcqs:update` or,
/// for what is assigned to a reviewer, `standard-mcqs:review`; hiding a screen
/// is a courtesy. A refusal arrives as an `ApiException`
/// carrying the server's own words.
class StandardMcqsRepository {
  final ApiClient _apiClient;

  StandardMcqsRepository({ApiClient? apiClient})
    : _apiClient = apiClient ?? ApiClient();

  static const _sets = AppConstants.standardMcqSetsEndpoint;

  static String _textPath(int id, McqLanguage language) =>
      '$_sets/$id/texts/${language.id}';

  Future<McqPage> list(McqFilter filter) async {
    final body = await _apiClient.get<dynamic>(
      _sets,
      queryParameters: {
        'level': ?filter.level,
        if (filter.topic.isNotEmpty) 'topic': filter.topic,
        if (filter.subject.isNotEmpty) 'subject': filter.subject,
        if (filter.search.isNotEmpty) 'q': filter.search,
        'language': ?filter.language?.id,
        if (filter.state.isNotEmpty) 'state': filter.state,
        'assignee': ?filter.assignee,
      },
    );
    return McqPage.fromJson(body);
  }

  Future<McqSet> get(int id) async =>
      McqSet.fromJson(await _apiClient.get<dynamic>('$_sets/$id'));

  /// A new lesson with its English text; the id of the lesson.
  Future<int> create(String code, List<int> levels, McqContent content) async {
    final body = await _apiClient.post<dynamic>(
      _sets,
      data: {'code': code, 'levels': levels, ...content.toJson()},
    );
    if (body case {'id': final int id}) return id;
    throw const FormatException('A new lesson came back without an id');
  }

  /// Saves a draft. [version] is the one the text was read with, 0 for a
  /// language not written yet.
  Future<void> save(
    int id,
    McqLanguage language,
    int version,
    McqContent content,
  ) => _apiClient.put<dynamic>(
    _textPath(id, language),
    data: {'version': version, ...content.toJson()},
  );

  Future<void> approve(int id, McqLanguage language, int version) =>
      _apiClient.post<dynamic>(
        '${_textPath(id, language)}/approve',
        data: {'version': version},
      );

  /// Takes the text out of use: classes are no longer offered it.
  Future<void> withdraw(int id, McqLanguage language, int version) =>
      _apiClient.post<dynamic>(
        '${_textPath(id, language)}/withdraw',
        data: {'version': version},
      );

  Future<List<McqHistoryEntry>> history(int id, McqLanguage language) async =>
      McqHistoryEntry.listFromJson(
        await _apiClient.get<dynamic>('${_textPath(id, language)}/history'),
      );

  /// Rows copied from a spreadsheet. A [preview] saves nothing; a save sends
  /// back the [versions] the preview answered, by lesson code.
  Future<McqPaste> pasteRows(
    McqLanguage language,
    int level,
    String text, {
    required bool preview,
    Map<String, int> versions = const {},
  }) async {
    final body = await _apiClient.post<dynamic>(
      AppConstants.standardMcqPasteEndpoint,
      data: {
        'language': language.id,
        'level': level,
        'text': text,
        'preview': preview,
        'versions': versions,
      },
    );
    return McqPaste.fromJson(body);
  }

  /// Gives the translations of the lessons [ids] to the reviewer [token] to
  /// check, or takes them away with no token. Answers how many changed.
  Future<int> assign(McqLanguage language, List<int> ids, int? token) async {
    final body = await _apiClient.post<dynamic>(
      AppConstants.standardMcqAssignEndpoint,
      data: {'language': language.id, 'ids': ids, 'token': token},
    );
    if (body case {'assigned': final int assigned}) return assigned;
    throw const FormatException('An assignment came back without its count');
  }

  Future<List<McqPerson>> reviewers() async {
    final body = await _apiClient.get<dynamic>(
      AppConstants.standardMcqReviewersEndpoint,
    );
    if (body case {'reviewers': final List<dynamic> reviewers}) {
      return [
        for (final reviewer in reviewers)
          McqPerson.fromJson(reviewer as Map<String, dynamic>),
      ];
    }
    throw const FormatException('No list of reviewers');
  }

  /// What is assigned to the member and still wants them.
  Future<McqReviews> myReviews() async => McqReviews.fromJson(
    await _apiClient.get<dynamic>(AppConstants.myMcqReviewsEndpoint),
  );

  Future<List<McqTerm>> terms(McqLanguage language) async =>
      McqTerm.listFromJson(
        await _apiClient.get<dynamic>(
          AppConstants.standardMcqTermsEndpoint,
          queryParameters: {'language': language.id},
        ),
      );

  /// An empty text removes a word.
  Future<void> saveTerm(McqLanguage language, McqTerm term) =>
      _apiClient.put<dynamic>(
        AppConstants.standardMcqTermsEndpoint,
        data: {
          'language': language.id,
          'kind': term.kind,
          'english': term.english,
          'text': term.text,
        },
      );
}
