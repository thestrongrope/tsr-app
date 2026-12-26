import 'dart:async';

import 'package:firebase_analytics/firebase_analytics.dart';
import 'package:flutter/widgets.dart';

import '../router/route_config.dart';

/// The custom analytics events of the key member actions.
///
/// Every event is a method here, so the whole list is in one file. Two rules
/// hold for all of them:
///
/// - **Nothing that identifies anyone.** No token number, name, email, class
///   id, file name or typed text. A parameter is a count or a value from a
///   small fixed set, which is why the methods take enums and not strings.
/// - **Logging never breaks the action.** A call returns at once and a failure
///   to send is swallowed: in a debug or test build Firebase may not be there.
///
/// Call a method after the action has succeeded, not when a button is tapped.
/// Collection is on in release builds only (`main.dart`).
class AppAnalytics {
  const AppAnalytics._();

  /// Where events go. A test replaces it to see what would be sent.
  static AnalyticsSink sink = _sendToFirebase;

  static void resetSink() => sink = _sendToFirebase;

  /// A member signed in.
  static void login(SignInMethod method) =>
      _log('login', {'method': method.name});

  /// A member sent the class registration form.
  static void registrationSubmitted() => _log('registration_submitted');

  /// The server accepted a teacher's class conduction. [offline] says whether
  /// the record had to wait on the device first.
  static void conductionRecorded({required bool offline}) =>
      _log('conduction_recorded', {'offline': '$offline'});

  /// A teacher published an MCQ for a class.
  static void mcqPublished(McqSource source) =>
      _log('mcq_published', {'source': source.name});

  /// A member submitted a class MCQ.
  static void quizSubmitted({required int unansweredCount}) =>
      _log('quiz_submitted', {'unanswered_count': unansweredCount});

  /// A member opened the Grand or Mega quiz from its banner. The quiz itself
  /// is taken outside the app.
  static void grandQuizOpened() => _log('grand_quiz_opened');

  /// A report screen was opened.
  static void reportOpened(Report report) =>
      _log('report_opened', {'report': report.value});

  /// A report was shared or downloaded. Only the ending of [fileName] is sent.
  static void reportExported(Report report, String fileName) => _log(
    'report_exported',
    {'report': report.value, 'format': _formatOf(fileName)},
  );

  /// A student was added or linked to a class.
  static void studentAdded(StudentAddMethod method) =>
      _log('student_added', {'method': method.name});

  /// A waiting registration was placed in a class or rejected.
  static void registrationDecided(RegistrationDecision decision) =>
      _log('registration_decided', {'decision': decision.name});

  /// The server accepted a member's feedback. [offline] says whether the
  /// message had to wait on the device first.
  static void feedbackSent({required bool offline}) =>
      _log('feedback_sent', {'offline': '$offline'});

  /// A member ran a search. Sent once per visit to the search screen, and
  /// never with what was typed.
  static void search() => _log('search');

  /// An article, video or guide was opened.
  static void libraryItemOpened(LibraryKind kind) =>
      _log('library_item_opened', {'kind': kind.name});

  /// A push notification was tapped. [type] is the payload's `type`.
  static void notificationOpened(String type) =>
      _log('notification_opened', {'type': _plainWord(type)});

  static void _log(String name, [Map<String, Object> parameters = const {}]) {
    unawaited(_send(name, parameters));
  }

  static Future<void> _send(String name, Map<String, Object> parameters) async {
    try {
      await sink(name, parameters);
    } catch (e) {
      debugPrint('Analytics event $name not sent: $e');
    }
  }

  static Future<void> _sendToFirebase(
    String name,
    Map<String, Object> parameters,
  ) => FirebaseAnalytics.instance.logEvent(
    name: name,
    parameters: parameters.isEmpty ? null : parameters,
  );

  static const _formats = {'pdf', 'xlsx', 'csv'};

  static String _formatOf(String fileName) {
    final ending = fileName.split('.').last.toLowerCase();
    return _formats.contains(ending) ? ending : 'other';
  }

  static final _word = RegExp(r'^[a-z][a-z_]{0,39}$');

  /// [value] when it is lower-case letters and underscores only, else "other".
  /// The type comes from a push payload: a digit or a symbol in it could be an
  /// id, so anything but a plain word is not sent.
  static String _plainWord(String value) =>
      _word.hasMatch(value) ? value : 'other';
}

typedef AnalyticsSink =
    Future<void> Function(String name, Map<String, Object> parameters);

enum SignInMethod { google, apple, password }

/// Where a published MCQ came from: written by the teacher, copied from another
/// class, or copied from the standard MCQs, as the server recorded it. Unknown
/// when the server gave no source.
enum McqSource { own, copied, standard, unknown }

enum StudentAddMethod { single, bulk, link }

enum RegistrationDecision { placed, rejected }

enum LibraryKind { article, video, guide }

/// The reports, by the name sent with `report_opened` and `report_exported`.
enum Report {
  conduction('conduction'),
  weekly('weekly'),
  summary('summary'),
  studentPerformance('student_performance'),
  studentMatrix('student_matrix'),
  tsr('tsr'),
  pending('pending'),
  subjectConduction('subject_conduction'),
  classSessions('class_sessions'),
  mcqSummary('mcq_summary'),
  mcqAdherence('mcq_adherence'),
  savedReport('saved_report'),
  activeTeachers('active_teachers'),
  quranLeaderboard('quran_leaderboard'),
  registrations('registrations');

  const Report(this.value);

  final String value;
}

const _reportRoutes = <String, Report>{
  RouteNames.adminConductionReport: Report.conduction,
  RouteNames.adminWeeklyReport: Report.weekly,
  RouteNames.adminSummaryReport: Report.summary,
  RouteNames.adminStudentPerformance: Report.studentPerformance,
  RouteNames.adminStudentMatrix: Report.studentMatrix,
  RouteNames.adminStudentRows: Report.studentPerformance,
  RouteNames.adminStudentMatrixRows: Report.studentMatrix,
  RouteNames.adminTsrReport: Report.tsr,
  RouteNames.adminPendingReport: Report.pending,
  RouteNames.adminSubjectConduction: Report.subjectConduction,
  RouteNames.adminClassSessions: Report.classSessions,
  RouteNames.adminClassSessionHistory: Report.classSessions,
  RouteNames.adminMcqSummary: Report.mcqSummary,
  RouteNames.adminMcqSummaryClass: Report.mcqSummary,
  RouteNames.adminMcqAdherence: Report.mcqAdherence,
  RouteNames.adminMcqAdherenceClass: Report.mcqAdherence,
  RouteNames.adminSavedReport: Report.savedReport,
  RouteNames.adminSavedReportRows: Report.savedReport,
  RouteNames.adminActiveTeachers: Report.activeTeachers,
  RouteNames.adminQuranLeaderboard: Report.quranLeaderboard,
  RouteNames.adminRegistrations: Report.registrations,
};

const _libraryRoutes = <String, LibraryKind>{
  RouteNames.articleDetail: LibraryKind.article,
  RouteNames.articleBySlug: LibraryKind.article,
  RouteNames.videoDetail: LibraryKind.video,
  RouteNames.classGuide: LibraryKind.guide,
  RouteNames.guideLink: LibraryKind.guide,
};

/// The event that opening the route named [routeName] sends, or null. Only the
/// route's name is read, never its path, which can carry an id.
(String, Map<String, Object>)? analyticsEventForRoute(String? routeName) {
  final report = _reportRoutes[routeName];
  if (report != null) return ('report_opened', {'report': report.value});

  final kind = _libraryRoutes[routeName];
  if (kind != null) return ('library_item_opened', {'kind': kind.name});

  return null;
}

/// Sends `report_opened` and `library_item_opened` as those screens open. A
/// navigator takes one observer instance, so make one per navigator.
class AppAnalyticsObserver extends NavigatorObserver {
  @override
  void didPush(Route<dynamic> route, Route<dynamic>? previousRoute) {
    final name = route.settings.name;
    final report = _reportRoutes[name];
    if (report != null) AppAnalytics.reportOpened(report);

    final kind = _libraryRoutes[name];
    if (kind != null) AppAnalytics.libraryItemOpened(kind);
  }
}
