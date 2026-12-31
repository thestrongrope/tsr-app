import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/services/app_analytics.dart';
import '../../../core/utils/share_bytes.dart';
import '../../auth/providers/auth_provider.dart';
import '../../reports/providers/reports_provider.dart';
import '../models/report_history.dart';
import '../models/saved_report.dart';
import '../models/saved_report_list.dart';
import '../repositories/saved_reports_repository.dart';
import 'report_make_provider.dart';

/// What the report screen asks for. A null value is not sent; [from] and [to]
/// are set only where the reader chose them.
typedef SavedReportQuery = ({
  String reportKey,
  int? gender,
  String? level,
  String search,
  String? country,
  String? city,
  String? from,
  String? to,
  // The page was opened and nothing on it changed since (621).
  bool opened,
});

/// The rows behind one figure of one row.
typedef SavedRowsQuery = ({
  String reportKey,
  int id,
  String figure,
  int gender,
  String? level,
  String? search,
  String? country,
  String? city,
  String? from,
  String? to,
});

/// The reports the server names. Watch it only for a person who may read
/// reports: the server refuses the others. An answer is kept, so typing in the
/// search asks once; a failure is not, so the next look asks again.
/// It holds the person's own reports, so another person signing in asks anew:
/// show it only from `asData`, as `value` still has the last person's list
/// while the new one loads or when it fails.
final savedReportListProvider =
    FutureProvider.autoDispose<List<SavedReportGroup>>((ref) async {
      ref.watch(currentUserProvider.select((user) => user?.id));
      final groups = await ref.watch(savedReportsRepositoryProvider).list();
      ref.keepAlive();
      return groups;
    }, retry: (retryCount, error) => null);

/// How many entries, or runs of one, the history pages ask for: the server's
/// most.
const reportHistoryCount = 200;

/// What the person ran (621). Not kept: the page asks each time.
final reportHistoryProvider = FutureProvider.autoDispose<List<HistoryEntry>>((
  ref,
) {
  ref.watch(currentUserProvider.select((user) => user?.id));
  return ref.watch(savedReportsRepositoryProvider).history(reportHistoryCount);
}, retry: (retryCount, error) => null);

/// The runs of one entry. Not kept either.
final reportRunsProvider = FutureProvider.autoDispose
    .family<ReportRuns, String>((ref, key) {
      ref.watch(currentUserProvider.select((user) => user?.id));
      return ref
          .watch(savedReportsRepositoryProvider)
          .runs(key, reportHistoryCount);
    }, retry: (retryCount, error) => null);

/// No automatic retry: the screen shows why it failed and offers one.
final savedReportProvider = FutureProvider.autoDispose
    .family<SavedReport, SavedReportQuery>(
      (ref, query) => SavedReportsRepository().run(
        query.reportKey,
        opened: query.opened,
        gender: query.gender,
        level: query.level,
        search: query.search,
        country: query.country,
        city: query.city,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

final savedReportRowsProvider = FutureProvider.autoDispose
    .family<SavedRows, SavedRowsQuery>(
      (ref, query) => SavedReportsRepository().rows(
        query.reportKey,
        query.id,
        figure: query.figure,
        gender: query.gender,
        level: query.level,
        search: query.search,
        country: query.country,
        city: query.city,
        from: query.from,
        to: query.to,
      ),
      retry: (retryCount, error) => null,
    );

/// One class's message, asked for with the filters of the answer on screen.
typedef SavedMessageRequest = ({
  String reportKey,
  int id,
  int gender,
  String? from,
  String? to,
  bool open,
});

/// A plain function, not a provider of the answer: nothing keeps the number.
typedef SendSavedMessage =
    Future<SavedMessage> Function(SavedMessageRequest request);

final sendSavedMessageProvider = Provider<SendSavedMessage>(
  (ref) =>
      (request) => SavedReportsRepository().message(
        request.reportKey,
        request.id,
        gender: request.gender,
        from: request.from,
        to: request.to,
        open: request.open,
      ),
);

/// Whether a window opened after a request may be blocked without the app
/// being told: true in a browser, where a launch always reports success.
final savedMessageInBrowserProvider = Provider<bool>((ref) => kIsWeb);

/// Fetches the report as a file and hands it to the share sheet, named after
/// [title]. A provider so a test can stand in for both.
typedef ShareSavedReport =
    Future<void> Function(
      SavedReportQuery query,
      String title,
      ReportFormat format,
    );

final shareSavedReportProvider = Provider<ShareSavedReport>(
  (ref) => (query, title, format) async {
    final bytes = await SavedReportsRepository().download(
      query.reportKey,
      format: format.name,
      gender: query.gender,
      level: query.level,
      search: query.search,
      country: query.country,
      city: query.city,
      from: query.from,
      to: query.to,
    );
    // The title comes from the server: nothing but letters and digits reaches
    // the file name.
    final name =
        '${title.replaceAll(RegExp('[^A-Za-z0-9]+'), '-')}.${format.name}';
    await shareBytes(bytes, name);
    AppAnalytics.reportExported(Report.savedReport, name);
  },
);
