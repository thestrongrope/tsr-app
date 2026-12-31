import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../../core/widgets/widgets.dart';
import '../models/report_history.dart';
import '../providers/report_make_provider.dart';
import '../providers/saved_reports_provider.dart';
import '../widgets/report_run_text.dart';
import '../widgets/saved_failure.dart';

/// The runs of one entry of the history (621). Only the person's own.
class ReportRunsScreen extends ConsumerStatefulWidget {
  ReportRunsScreen({required this.reportKey}) : super(key: ValueKey(reportKey));

  final String reportKey;

  @override
  ConsumerState<ReportRunsScreen> createState() => _ReportRunsScreenState();
}

class _ReportRunsScreenState extends ConsumerState<ReportRunsScreen> {
  void _reload() => ref.invalidate(reportRunsProvider(widget.reportKey));

  Future<void> _open(ReportRun run) async {
    await context.push(runAddress(widget.reportKey, run), extra: run.search);
    // Opening it added a run.
    if (mounted) _reload();
  }

  /// [last] is whether no other run is shown, so the page has nothing left.
  Future<void> _remove(int id, {required bool last}) async {
    final yes = await confirmRemove(
      context,
      title: 'Remove this run?',
      text: 'It leaves your history. This cannot be undone.',
    );
    if (!yes || !mounted) return;
    try {
      await ref
          .read(savedReportsRepositoryProvider)
          .removeRun(widget.reportKey, id);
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
    AppSnackBar.showSuccess(context, message: 'Removed.');
    if (!last) {
      _reload();
    } else if (context.canPop()) {
      context.pop();
    } else {
      context.go(AppRoutes.adminMyQueries);
    }
  }

  @override
  Widget build(BuildContext context) {
    final history = ref.watch(reportRunsProvider(widget.reportKey));
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(history.asData?.value.title ?? 'Runs'),
        actions: [
          IconButton(
            tooltip: 'Refresh the runs',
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
            children: history.when(
              loading: () => const [Center(child: CircularProgressIndicator())],
              error: (error, _) => [
                SavedFailure(
                  error: error,
                  fallback: 'The runs could not be loaded.',
                  onRetry: _reload,
                ),
              ],
              data: _body,
            ),
          ),
        ),
      ),
    );
  }

  List<Widget> _body(ReportRuns history) => [
    Text(
      history.canOpen
          ? opensOnTodaysFigures
          : 'This cannot be opened here any more, so its runs are only listed.',
    ),
    const SizedBox(height: AppTheme.spacingMD),
    if (history.runs.isEmpty) const Text('There are no runs to show.'),
    for (final run in history.runs)
      _runCard(run, canOpen: history.canOpen, last: history.runs.length == 1),
  ];

  Widget _runCard(ReportRun run, {required bool canOpen, required bool last}) {
    final at = run.ranAt;
    final rows = run.rows;
    final open = canOpen ? () => _open(run) : null;
    final lines = [
      ?runFiltersText(run),
      ?runDatesText(run),
      [
        if (rows != null) rows == 1 ? '1 row' : '$rows rows',
        'from ${runSource(run.app)}',
      ].join(', '),
    ];
    return Card(
      key: ValueKey('run-${run.id}'),
      elevation: 0,
      color: AppTheme.lightGreen,
      margin: const EdgeInsets.only(bottom: AppTheme.spacingMD),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          ListTile(
            title: Text(
              at == null
                  ? 'Run'
                  : DateFormat('d MMM y, h:mm a').format(at.toLocal()),
            ),
            subtitle: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [for (final line in lines) Text(line)],
            ),
            trailing: canOpen ? const Icon(Icons.chevron_right) : null,
            onTap: open,
          ),
          OverflowBar(
            alignment: MainAxisAlignment.end,
            children: [
              if (open != null)
                TextButton(onPressed: open, child: const Text('Open')),
              TextButton(
                onPressed: () => _remove(run.id!, last: last),
                child: const Text('Remove'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}
