import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/services/app_analytics.dart';
import '../../../core/utils/share_bytes.dart';
import '../../reports/providers/reports_provider.dart';
import '../models/saved_report.dart';
import '../repositories/saved_reports_repository.dart';

/// What the report screen asks for. A null gender or level is not sent.
typedef SavedReportQuery = ({
  String reportKey,
  int? gender,
  String? level,
  String search,
});

/// The rows behind one figure of one row.
typedef SavedRowsQuery = ({
  String reportKey,
  int id,
  String figure,
  int gender,
});

/// No automatic retry: the screen shows why it failed and offers one.
final savedReportProvider = FutureProvider.autoDispose
    .family<SavedReport, SavedReportQuery>(
      (ref, query) => SavedReportsRepository().run(
        query.reportKey,
        gender: query.gender,
        level: query.level,
        search: query.search,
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
      ),
      retry: (retryCount, error) => null,
    );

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
    );
    // The title comes from the server: nothing but letters and digits reaches
    // the file name.
    final name =
        '${title.replaceAll(RegExp('[^A-Za-z0-9]+'), '-')}.${format.name}';
    await shareBytes(bytes, name);
    AppAnalytics.reportExported(Report.savedReport, name);
  },
);
