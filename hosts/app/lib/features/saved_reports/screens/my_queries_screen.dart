import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../../core/widgets/widgets.dart';
import '../models/report_history.dart';
import '../models/saved_report_list.dart';
import '../providers/report_make_provider.dart';
import '../providers/saved_reports_provider.dart';
import '../widgets/report_run_text.dart';
import '../widgets/saved_failure.dart';
import '../widgets/short_name_dialog.dart';

/// "My queries" (535, 621): the reports the person made, with their short
/// names, and what they ran. Only theirs.
class MyQueriesScreen extends ConsumerStatefulWidget {
  const MyQueriesScreen({super.key});

  @override
  ConsumerState<MyQueriesScreen> createState() => _MyQueriesScreenState();
}

class _MyQueriesScreenState extends ConsumerState<MyQueriesScreen> {
  void _reload() {
    ref.invalidate(savedReportListProvider);
    ref.invalidate(reportHistoryProvider);
  }

  /// Running or removing changes both lists.
  Future<void> _go(String address, {String? search}) async {
    await context.push(address, extra: search);
    if (mounted) _reload();
  }

  Future<void> _remove({
    required String text,
    required Future<void> Function() remove,
  }) async {
    final yes = await confirmRemove(
      context,
      title: 'Remove this query?',
      text: text,
    );
    if (!yes || !mounted) return;
    try {
      await remove();
    } catch (e) {
      if (!mounted) return;
      AppSnackBar.showError(
        context,
        message: savedFailureText(e, 'That did not work. Please try again.'),
      );
      // It may be gone already.
      _reload();
      return;
    }
    if (!mounted) return;
    _reload();
    AppSnackBar.showSuccess(context, message: 'Removed.');
  }

  Future<void> _name(
    String title, {
    required Future<void> Function(String? shortName, int? days) submit,
    String? current,
    bool askDays = false,
  }) async {
    final done = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (_) => ShortNameDialog(
        title: title,
        current: current,
        askDays: askDays,
        submit: submit,
      ),
    );
    if (done != true || !mounted) return;
    _reload();
    AppSnackBar.showSuccess(context, message: 'Saved.');
  }

  Future<void> _rename(SavedReportEntry report) => _name(
    'Short name',
    current: report.shortName,
    submit: (shortName, _) => ref
        .read(savedReportsRepositoryProvider)
        .setShortName(report.key, shortName),
  );

  Future<void> _save(HistoryEntry entry) => _name(
    'Save this query',
    askDays: entry.needsDays,
    // With nothing to clear, the dialog always gives a name.
    submit: (shortName, days) => ref
        .read(savedReportsRepositoryProvider)
        .saveQuestion(entry.key, shortName: shortName!, days: days),
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: AppTheme.backgroundLight,
    appBar: AppBar(
      title: const Text('My queries'),
      actions: [
        IconButton(
          tooltip: 'Refresh the lists',
          icon: const Icon(Icons.refresh),
          onPressed: _reload,
        ),
      ],
    ),
    body: ContentWidthCap(
      child: RefreshIndicator(
        onRefresh: () async => _reload(),
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: [
            const Text(opensOnTodaysFigures),
            const SizedBox(height: AppTheme.spacingMD),
            const AppSectionHeader(title: 'My reports'),
            const SizedBox(height: AppTheme.spacingMD),
            ..._saved(),
            const SizedBox(height: AppTheme.sectionSpacing),
            const AppSectionHeader(title: 'History'),
            const SizedBox(height: AppTheme.spacingMD),
            ..._history(),
          ],
        ),
      ),
    ),
  );

  List<Widget> _saved() => ref
      .watch(savedReportListProvider)
      .when(
        loading: () => const [Center(child: CircularProgressIndicator())],
        error: (error, _) => [
          SavedFailure(
            error: error,
            fallback: 'Your saved queries could not be loaded.',
            onRetry: () => ref.invalidate(savedReportListProvider),
          ),
        ],
        data: (groups) {
          final mine = [
            for (final group in groups)
              for (final report in group.reports)
                if (report.mine) report,
          ];
          if (mine.isEmpty) return const [Text('You have not saved any yet.')];
          return [for (final report in mine) _savedCard(report)];
        },
      );

  List<Widget> _history() => ref
      .watch(reportHistoryProvider)
      .when(
        loading: () => const [Center(child: CircularProgressIndicator())],
        error: (error, _) => [
          SavedFailure(
            error: error,
            fallback: 'Your history could not be loaded.',
            onRetry: () => ref.invalidate(reportHistoryProvider),
          ),
        ],
        data: (entries) => [
          if (entries.isEmpty)
            const Text(
              'Reports and queries you run appear here, in TSR or through an '
              'AI app.',
            ),
          for (final entry in entries) _historyCard(entry),
        ],
      );

  Widget _savedCard(SavedReportEntry report) {
    final shortName = report.shortName;
    final madeWith = report.madeWith;
    return _card(
      key: 'saved-${report.key}',
      title: report.title,
      lines: [
        shortName == null ? 'No short name' : 'Short name: $shortName',
        if (madeWith != null) 'Made with $madeWith',
        _lastRun(report),
      ],
      open: AppRoutes.adminSavedReportPath(report.key),
      actions: [
        if (report.times > 0) _runsButton(report.key),
        TextButton(
          onPressed: () => _rename(report),
          child: Text(
            shortName == null ? 'Give a short name' : 'Change short name',
          ),
        ),
        TextButton(
          onPressed: () => _remove(
            text:
                'The report is deleted, for everyone too if you shared it. '
                'This cannot be undone.',
            remove: () =>
                ref.read(savedReportsRepositoryProvider).remove(report.key),
          ),
          child: const Text('Remove'),
        ),
      ],
    );
  }

  Widget _historyCard(HistoryEntry entry) {
    final last = entry.last;
    return _card(
      key: 'history-${entry.key}',
      title: entry.title,
      lines: [
        if (entry.description.isNotEmpty) entry.description,
        _ran(entry),
        if (last != null) ...[?runFiltersText(last), ?runDatesText(last)],
        if (!entry.canOpen) _whyClosed(entry),
        if (entry.canOpen && !entry.canSave && _askedWithSearch(entry))
          'It has a search, so it cannot be saved.',
      ],
      open: entry.canOpen ? runAddress(entry.key, last) : null,
      search: last?.search,
      actions: [
        if (entry.hasRuns) _runsButton(entry.key),
        if (entry.canSave)
          TextButton(onPressed: () => _save(entry), child: const Text('Save')),
        TextButton(
          onPressed: () => _remove(
            text:
                'It leaves your history, with all its runs. This cannot be '
                'undone.',
            remove: () => ref
                .read(savedReportsRepositoryProvider)
                .removeHistory(entry.key),
          ),
          child: const Text('Remove'),
        ),
      ],
    );
  }

  Widget _runsButton(String key) => TextButton(
    onPressed: () => _go(AppRoutes.adminReportRunsPath(key)),
    child: const Text('Runs'),
  );

  /// One report or query: tapping it or Open runs it on today's figures. A
  /// null [open] cannot be opened here; [search] is kept out of the address.
  Widget _card({
    required String key,
    required String title,
    required List<String> lines,
    required String? open,
    required List<Widget> actions,
    String? search,
  }) {
    final run = open == null ? null : () => _go(open, search: search);
    return Card(
      key: ValueKey(key),
      elevation: 0,
      color: AppTheme.lightGreen,
      margin: const EdgeInsets.only(bottom: AppTheme.spacingMD),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          ListTile(
            title: Text(title),
            subtitle: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [for (final line in lines) Text(line)],
            ),
            trailing: run == null ? null : const Icon(Icons.chevron_right),
            onTap: run,
          ),
          OverflowBar(
            alignment: MainAxisAlignment.end,
            children: [
              if (run != null)
                TextButton(onPressed: run, child: const Text('Open')),
              ...actions,
            ],
          ),
        ],
      ),
    );
  }
}

String _day(DateTime at) => DateFormat('d MMM y').format(at.toLocal());

String _times(int times) => times == 1 ? '1 time' : '$times times';

String _lastRun(SavedReportEntry report) {
  final at = report.lastRunAt;
  if (at == null || report.times == 0) return 'Not run yet';
  return 'Last run ${_day(at)}, ${_times(report.times)}';
}

/// "Last run 28 Dec 2026, 3 times, from Claude Code".
String _ran(HistoryEntry entry) {
  final at = entry.lastRunAt;
  return [
    at == null ? 'Run' : 'Last run ${_day(at)}',
    if (entry.times > 1) _times(entry.times),
    'from ${runSource(entry.app)}',
  ].join(', ');
}

bool _askedWithSearch(HistoryEntry entry) =>
    entry.key.startsWith('asked-') && entry.last?.search != null;

/// A question without runs is about one student, or can no longer be prepared,
/// and the server does not say which; anything else that does not open is gone
/// or no longer the person's.
String _whyClosed(HistoryEntry entry) =>
    entry.key.startsWith('asked-') && !entry.hasRuns
    ? 'It does not open here. A question about one student is run again '
          'in your AI app.'
    : 'It can no longer be opened here.';
