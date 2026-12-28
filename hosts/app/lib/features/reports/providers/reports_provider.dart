import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/services/app_analytics.dart';
import '../../../core/utils/share_bytes.dart';
import '../models/class_sessions_report.dart';
import '../models/conduction_report.dart';
import '../models/pending_report.dart';
import '../models/mcq_summary_report.dart';
import '../models/quran_leaderboard.dart';
import '../models/student_matrix.dart';
import '../models/student_performance.dart';
import '../models/student_rows.dart';
import '../models/tsr_report.dart';
import '../models/this_week.dart';
import '../models/removed_registrations.dart';
import '../models/unplaced_registrations.dart';
import '../repositories/reports_repository.dart';

/// Hands a report file to the person, then counts the export.
Future<void> _shareReport(
  Report report,
  List<int> bytes,
  String fileName,
) async {
  await shareBytes(bytes, fileName);
  AppAnalytics.reportExported(report, fileName);
}

/// What the conduction screen asks for. A record, so equal choices share one
/// cached answer. Null means "the server's default".
typedef ConductionQuery = ({int? gender, int? year, int? week, String? level});

/// No automatic retry: Riverpod's default would keep the screen loading through
/// backed-off attempts, hiding the retry the screen offers (as for the release
/// notes).
final conductionReportProvider = FutureProvider.autoDispose
    .family<ConductionReport, ConductionQuery>(
      (ref, query) => ReportsRepository().getConduction(
        gender: query.gender,
        year: query.year,
        week: query.week,
        level: query.level,
      ),
      retry: (retryCount, error) => null,
    );

enum ReportFormat { xlsx, pdf }

/// Fetches the report as a file and hands it to the share sheet. A provider so
/// a test can stand in for the network and the sheet; it throws if the file
/// cannot be fetched, and the screen says so.
typedef ShareConduction =
    Future<void> Function(ConductionQuery query, ReportFormat format);

final shareConductionProvider = Provider<ShareConduction>(
  (ref) => (query, format) async {
    final bytes = await ReportsRepository().downloadConduction(
      format: format.name,
      gender: query.gender,
      year: query.year,
      week: query.week,
      level: query.level,
    );
    await _shareReport(
      Report.conduction,
      bytes,
      'Conduction-week-${query.week}-${query.year}'
      '.${format.name}',
    );
  },
);

/// The all-weeks details file (CSV) for the gender and week on screen. Throws
/// an `ApiException` with 404 when there is no data, so no empty file is shared.
typedef ShareConductionAllWeeks = Future<void> Function(ConductionQuery query);

final shareConductionAllWeeksProvider = Provider<ShareConductionAllWeeks>(
  (ref) => (query) async {
    final bytes = await ReportsRepository().downloadConductionAllWeeks(
      gender: query.gender,
      year: query.year,
      week: query.week,
    );
    await _shareReport(
      Report.conduction,
      bytes,
      'Conduction-all-weeks-${query.week}-${query.year}.csv',
    );
  },
);

/// What the student performance screen asks for; `YYYY-MM-DD` dates, null for
/// the server's default (the last 30 days).
typedef StudentsQuery = ({int? gender, String? from, String? to});

final studentsReportProvider = FutureProvider.autoDispose
    .family<StudentsReport, StudentsQuery>(
      (ref, query) => ReportsRepository().getStudents(
        gender: query.gender,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

/// Which student matrix: the last 3, 6 or 12 months, and whether only the
/// students of the classes the member teaches.
typedef StudentMatrixQuery = ({int months, bool own});

final studentMatrixProvider = FutureProvider.autoDispose
    .family<StudentMatrix, StudentMatrixQuery>(
      (ref, query) => ReportsRepository().getStudentMatrix(
        months: query.months,
        own: query.own,
      ),
      retry: (retryCount, error) => null,
    );

/// As [ShareSummary], for the student matrix: what is on screen.
typedef ShareStudentMatrix =
    Future<void> Function(StudentMatrixQuery query, ReportFormat format);

final shareStudentMatrixProvider = Provider<ShareStudentMatrix>(
  (ref) => (query, format) async {
    final bytes = await ReportsRepository().downloadStudentMatrix(
      format: format.name,
      months: query.months,
      own: query.own,
    );
    await _shareReport(
      Report.studentMatrix,
      bytes,
      'Student-matrix-${query.months}-months.${format.name}',
    );
  },
);

/// What the TSR at a glance screen asks for; `YYYY-MM-DD` dates, null for the
/// server's default (the last 14 days).
typedef TsrQuery = ({int? gender, String? from, String? to});

final tsrReportProvider = FutureProvider.autoDispose
    .family<TsrReport, TsrQuery>(
      (ref, query) => ReportsRepository().getTsr(
        gender: query.gender,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

/// As [ShareSummary], for the student performance report: the dates, gender,
/// level and class on screen.
typedef ShareStudents =
    Future<void> Function(
      StudentsQuery query,
      String? level,
      String? className,
      ReportFormat format,
    );

final shareStudentsProvider = Provider<ShareStudents>(
  (ref) => (query, level, className, format) async {
    final bytes = await ReportsRepository().downloadStudents(
      format: format.name,
      gender: query.gender,
      from: query.from,
      to: query.to,
      level: level,
      className: className,
    );
    await _shareReport(
      Report.studentPerformance,
      bytes,
      'Students-${query.from}-to-${query.to}.${format.name}',
    );
  },
);

/// As [ShareSummary], for TSR at a glance.
typedef ShareTsr = Future<void> Function(TsrQuery query, ReportFormat format);

final shareTsrProvider = Provider<ShareTsr>(
  (ref) => (query, format) async {
    final bytes = await ReportsRepository().downloadTsr(
      format: format.name,
      gender: query.gender,
      from: query.from,
      to: query.to,
    );
    await _shareReport(
      Report.tsr,
      bytes,
      'TSR-${query.from}-to-${query.to}.${format.name}',
    );
  },
);

/// What the pending screen asks for; `YYYY-MM-DD` days, both or neither, null
/// for the server's default (the last 4 weeks to yesterday).
typedef PendingQuery = ({int? gender, String? fromDay, String? toDay});

final pendingReportProvider = FutureProvider.autoDispose
    .family<PendingReport, PendingQuery>(
      (ref, query) => ReportsRepository().getPending(
        gender: query.gender,
        fromDay: query.fromDay,
        toDay: query.toDay,
      ),
      retry: (retryCount, error) => null,
    );

/// As [ShareSummary], for the pending report.
typedef SharePending =
    Future<void> Function(
      PendingQuery query,
      String? level,
      ReportFormat format,
    );

final sharePendingProvider = Provider<SharePending>(
  (ref) => (query, level, format) async {
    final bytes = await ReportsRepository().downloadPending(
      format: format.name,
      gender: query.gender,
      fromDay: query.fromDay,
      toDay: query.toDay,
      level: level,
    );
    await _shareReport(
      Report.pending,
      bytes,
      'Pending-${query.fromDay}-to-${query.toDay}.${format.name}',
    );
  },
);

/// Previews or sends a reminder to one teacher (#586). A provider so a test can
/// stand in for the network and no test can send a real push.
typedef NudgeTeacher =
    Future<PendingNudge> Function(
      PendingQuery query,
      int teacherToken, {
      required bool send,
    });

final nudgeTeacherProvider = Provider<NudgeTeacher>(
  (ref) =>
      (query, teacherToken, {required send}) =>
          ReportsRepository().nudgePending(
            teacherToken: teacherToken,
            fromDay: query.fromDay,
            toDay: query.toDay,
            send: send,
          ),
);

/// The class sessions list for a gender; null for the server's default.
final classSessionsReportProvider = FutureProvider.autoDispose
    .family<ClassSessionsReport, int?>(
      (ref, gender) => ReportsRepository().getClassSessions(gender: gender),
      retry: (retryCount, error) => null,
    );

/// Whose sessions, and over which days (416); no days asks for all of them.
typedef ClassSessionHistoryQuery = ({int classId, String? from, String? to});

/// One class's sessions, newest first.
final classSessionHistoryProvider = FutureProvider.autoDispose
    .family<ClassSessionHistory, ClassSessionHistoryQuery>(
      (ref, query) => ReportsRepository().getClassSessionHistory(
        query.classId,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

/// Every permitted class's sessions (CSV) for a gender. Throws an
/// `ApiException` with 404 when there are none, so no empty file is shared.
typedef ShareClassSessionsAll = Future<void> Function(int gender);

final shareClassSessionsAllProvider = Provider<ShareClassSessionsAll>(
  (ref) => (gender) async {
    final bytes = await ReportsRepository().downloadClassSessionsAll(
      gender: gender,
    );
    await _shareReport(
      Report.classSessions,
      bytes,
      'Class-sessions-all-$gender.csv',
    );
  },
);

/// As [ShareSubjectConduction], for one class's history.
typedef ShareClassSessions =
    Future<void> Function(int classId, ReportFormat format);

final shareClassSessionsProvider = Provider<ShareClassSessions>(
  (ref) => (classId, format) async {
    final bytes = await ReportsRepository().downloadClassSessionHistory(
      classId: classId,
      format: format.name,
    );
    await _shareReport(
      Report.classSessions,
      bytes,
      'Class-sessions-$classId.${format.name}',
    );
  },
);

/// What the MCQ summary screen asks for; `YYYY-MM-DD` dates, null for the
/// server's default (the last 30 days).
typedef McqSummaryQuery = ({int? gender, String? from, String? to});

final mcqSummaryReportProvider = FutureProvider.autoDispose
    .family<McqSummaryReport, McqSummaryQuery>(
      (ref, query) => ReportsRepository().getMcqSummary(
        gender: query.gender,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

/// The classes in view, as one CSV. Throws an `ApiException` with 404 when
/// the server has nothing to send, so no empty file is shared.
typedef ShareMcqSummaryAll =
    Future<void> Function({
      required List<int> classIds,
      required int gender,
      required String from,
      required String to,
    });

final shareMcqSummaryAllProvider = Provider<ShareMcqSummaryAll>(
  (ref) =>
      ({required classIds, required gender, required from, required to}) async {
        final bytes = await ReportsRepository().downloadMcqSummaryAll(
          classIds: classIds,
          gender: gender,
          from: from,
          to: to,
        );
        await _shareReport(
          Report.mcqSummary,
          bytes,
          'MCQ-summary-all-$gender-$from-to-$to.csv',
        );
      },
);

/// One class's students for the period the list answered for.
typedef McqSummaryClassQuery = ({
  int classId,
  int? gender,
  String? from,
  String? to,
});

final mcqSummaryClassProvider = FutureProvider.autoDispose
    .family<McqSummaryDetail, McqSummaryClassQuery>(
      (ref, query) => ReportsRepository().getMcqSummaryClass(
        classId: query.classId,
        gender: query.gender,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

/// As [ShareClassSessions], for a class's MCQ summary.
typedef ShareMcqSummaryClass =
    Future<void> Function(McqSummaryClassQuery query, ReportFormat format);

final shareMcqSummaryClassProvider = Provider<ShareMcqSummaryClass>(
  (ref) => (query, format) async {
    final bytes = await ReportsRepository().downloadMcqSummaryClass(
      classId: query.classId,
      format: format.name,
      gender: query.gender,
      from: query.from,
      to: query.to,
    );
    await _shareReport(
      Report.mcqSummary,
      bytes,
      'MCQ-summary-${query.classId}-${query.from}-to-${query.to}'
      '.${format.name}',
    );
  },
);

/// Opens a link in another app (the dialer, WhatsApp); false when nothing can.
typedef LaunchLink = Future<bool> Function(Uri uri);

/// What the This week buttons call; the default hands the link to the phone.
/// A provider so a test can see which link would have opened.
final thisWeekLaunchProvider = Provider<LaunchLink>(
  (ref) =>
      (uri) => launchUrl(uri, mode: LaunchMode.externalApplication),
);

/// The coordinator's weekly review (#615), for a gender; null for the server's
/// default.
final thisWeekProvider = FutureProvider.autoDispose.family<ThisWeek, int?>(
  (ref, gender) => ReportsRepository().getThisWeek(gender: gender),
  retry: (retryCount, error) => null,
);

/// What one class taught in each of the last eight weeks (#615).
final classAlignmentProvider = FutureProvider.autoDispose
    .family<ClassAlignment, int>(
      (ref, classId) => ReportsRepository().getClassAlignment(classId),
      retry: (retryCount, error) => null,
    );

/// The people waiting to be placed, for a gender; null for the server's default.
final registrationsProvider = FutureProvider.autoDispose
    .family<UnplacedRegistrations, int?>(
      (ref, gender) => ReportsRepository().getRegistrations(gender: gender),
      retry: (retryCount, error) => null,
    );

/// As [registrationsProvider], for those of them never in a class.
final newlyRegisteredProvider = FutureProvider.autoDispose
    .family<UnplacedRegistrations, int?>(
      (ref, gender) => ReportsRepository().getNewlyRegistered(gender: gender),
      retry: (retryCount, error) => null,
    );

/// The people removed from a class and in none now, for a gender.
final removedRegistrationsProvider = FutureProvider.autoDispose
    .family<RemovedRegistrations, int?>(
      (ref, gender) =>
          ReportsRepository().getRemovedRegistrations(gender: gender),
      retry: (retryCount, error) => null,
    );

/// The classes a waiting registration could be placed in, by registration id.
final registrationClassesProvider = FutureProvider.autoDispose
    .family<List<PlacementClass>, int>(
      (ref, registrationId) =>
          ReportsRepository().getRegistrationClasses(registrationId),
      retry: (retryCount, error) => null,
    );

/// Places a waiting registrant in a class (registration id, class id).
typedef PlaceRegistrant =
    Future<void> Function(int registrationId, int classId);

final placeRegistrantProvider = Provider<PlaceRegistrant>(
  (ref) => (registrationId, classId) async {
    await ReportsRepository().placeRegistrant(registrationId, classId);
    AppAnalytics.registrationDecided(RegistrationDecision.placed);
  },
);

/// Rejects a waiting registrant with a reason (registration id, reason).
typedef RejectRegistrant =
    Future<void> Function(int registrationId, String reason);

final rejectRegistrantProvider = Provider<RejectRegistrant>(
  (ref) => (registrationId, reason) async {
    await ReportsRepository().rejectRegistrant(registrationId, reason);
    AppAnalytics.registrationDecided(RegistrationDecision.rejected);
  },
);

/// As [ShareActiveTeachers], for the waiting registrations of a gender.
typedef ShareRegistrations =
    Future<void> Function(int? gender, ReportFormat format);

final shareRegistrationsProvider = Provider<ShareRegistrations>(
  (ref) => (gender, format) async {
    final bytes = await ReportsRepository().downloadRegistrations(
      format: format.name,
      gender: gender,
    );
    await _shareReport(
      Report.registrations,
      bytes,
      'Registrations.${format.name}',
    );
  },
);

/// As [shareRegistrationsProvider], for the registrations already placed in a
/// class (#637).
final shareAllocatedRegistrationsProvider = Provider<ShareRegistrations>(
  (ref) => (gender, format) async {
    final bytes = await ReportsRepository().downloadAllocatedRegistrations(
      format: format.name,
      gender: gender,
    );
    await _shareReport(
      Report.registrations,
      bytes,
      'Registrations-placed.${format.name}',
    );
  },
);

final shareNewlyRegisteredProvider = Provider<ShareRegistrations>(
  (ref) => (gender, format) async {
    final bytes = await ReportsRepository().downloadNewlyRegistered(
      format: format.name,
      gender: gender,
    );
    await _shareReport(
      Report.registrations,
      bytes,
      'Registrations-new.${format.name}',
    );
  },
);

final shareRemovedRegistrationsProvider = Provider<ShareRegistrations>(
  (ref) => (gender, format) async {
    final bytes = await ReportsRepository().downloadRemovedRegistrations(
      format: format.name,
      gender: gender,
    );
    await _shareReport(
      Report.registrations,
      bytes,
      'Registrations-removed.${format.name}',
    );
  },
);

/// What the leaderboard screen asks for; `YYYY-MM-DD` dates, null for the
/// server's default (the last year), [level] a level name, null for all,
/// [minimum] the fewest recitations in the period a member needs to be listed.
typedef QuranLeaderboardQuery = ({
  int? gender,
  String? from,
  String? to,
  String? level,
  int minimum,
});

final quranLeaderboardProvider = FutureProvider.autoDispose
    .family<QuranLeaderboard, QuranLeaderboardQuery>(
      (ref, query) => ReportsRepository().getQuranLeaderboard(
        gender: query.gender,
        from: query.from,
        to: query.to,
        level: query.level,
        minimum: query.minimum,
      ),
      retry: (retryCount, error) => null,
    );

/// As [ShareActiveTeachers], for the leaderboard of a period.
typedef ShareQuranLeaderboard =
    Future<void> Function(QuranLeaderboardQuery query, ReportFormat format);

final shareQuranLeaderboardProvider = Provider<ShareQuranLeaderboard>(
  (ref) => (query, format) async {
    final bytes = await ReportsRepository().downloadQuranLeaderboard(
      format: format.name,
      gender: query.gender,
      from: query.from,
      to: query.to,
      level: query.level,
      minimum: query.minimum,
    );
    await _shareReport(
      Report.quranLeaderboard,
      bytes,
      'Quran-leaderboard.${format.name}',
    );
  },
);

/// Whose rows, in which class and over which period (416). The gender is the
/// performance report's only, and [own] the matrix's only; a null day is left
/// to the server.
typedef StudentRowsQuery = ({
  StudentRowsSource source,
  String token,
  int classId,
  int? gender,
  String? from,
  String? to,
  bool own,
});

final studentRowsProvider = FutureProvider.autoDispose
    .family<StudentRows, StudentRowsQuery>(
      (ref, query) => ReportsRepository().getStudentRows(
        source: query.source,
        token: query.token,
        classId: query.classId,
        gender: query.gender,
        from: query.from,
        to: query.to,
        own: query.own,
      ),
      retry: (retryCount, error) => null,
    );
