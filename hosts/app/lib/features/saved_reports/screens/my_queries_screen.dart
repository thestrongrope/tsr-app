import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../../core/widgets/widgets.dart';
import '../models/saved_question.dart';
import '../models/saved_report.dart';
import '../models/saved_report_list.dart';
import '../providers/report_make_provider.dart';
import '../providers/saved_reports_provider.dart';
import '../widgets/saved_failure.dart';
import '../widgets/short_name_dialog.dart';

/// "My queries" (535): the reports the person made, with their short names,
/// and the latest queries they asked. Only theirs.
class MyQueriesScreen extends ConsumerStatefulWidget {
  const MyQueriesScreen({super.key});

  @override
  ConsumerState<MyQueriesScreen> createState() => _MyQueriesScreenState();
}

class _MyQueriesScreenState extends ConsumerState<MyQueriesScreen> {
  void _reload() {
    ref.invalidate(savedReportListProvider);
    ref.invalidate(latestQuestionsProvider);
  }

  Future<void> _remove({
    required String text,
    required Future<void> Function() remove,
  }) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        title: const Text('Remove this query?'),
        content: Text(text),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialog).pop(false),
            child: const Text('Cancel'),
          ),
          TextButton(
            onPressed: () => Navigator.of(dialog).pop(true),
            child: const Text('Remove'),
          ),
        ],
      ),
    );
    if (yes != true || !mounted) return;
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

  Future<void> _save(SavedQuestion question) => _name(
    'Save this query',
    askDays: question.needsDays,
    // With nothing to clear, the dialog always gives a name.
    submit: (shortName, days) => ref
        .read(savedReportsRepositoryProvider)
        .saveQuestion(question.key, shortName: shortName!, days: days),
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
            const AppSectionHeader(title: 'Saved'),
            const SizedBox(height: AppTheme.spacingMD),
            ..._saved(),
            const SizedBox(height: AppTheme.sectionSpacing),
            const AppSectionHeader(title: 'Latest'),
            const SizedBox(height: AppTheme.spacingMD),
            ..._latest(),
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

  List<Widget> _latest() => ref
      .watch(latestQuestionsProvider)
      .when(
        loading: () => const [Center(child: CircularProgressIndicator())],
        error: (error, _) => [
          SavedFailure(
            error: error,
            fallback: 'Your latest queries could not be loaded.',
            onRetry: () => ref.invalidate(latestQuestionsProvider),
          ),
        ],
        data: (questions) => [
          if (questions.isEmpty)
            const Text('Questions you ask through an AI app appear here.'),
          for (final question in questions) _latestCard(question),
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
      ],
      open: AppRoutes.adminSavedReportPath(report.key),
      actions: [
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

  Widget _latestCard(SavedQuestion question) => _card(
    key: question.key,
    title: question.title,
    lines: [
      if (question.description.isNotEmpty) question.description,
      _asked(question),
      if (question.search != null) 'Search: ${question.search}',
      ?_dates(question),
      if (!question.canSave && question.search != null)
        'It has a search, so it cannot be saved.',
    ],
    open: AppRoutes.adminSavedReportPath(
      question.key,
      search: question.search,
      from: question.from,
      to: question.to,
    ),
    actions: [
      if (question.canSave)
        TextButton(onPressed: () => _save(question), child: const Text('Save')),
      TextButton(
        onPressed: () => _remove(
          text: 'It leaves your latest list. This cannot be undone.',
          remove: () => ref
              .read(savedReportsRepositoryProvider)
              .removeQuestion(question.key),
        ),
        child: const Text('Remove'),
      ),
    ],
  );

  /// One query: tapping it or Open runs it on today's figures.
  Widget _card({
    required String key,
    required String title,
    required List<String> lines,
    required String open,
    required List<Widget> actions,
  }) => Card(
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
          trailing: const Icon(Icons.chevron_right),
          onTap: () => context.push(open),
        ),
        OverflowBar(
          alignment: MainAxisAlignment.end,
          children: [
            TextButton(
              onPressed: () => context.push(open),
              child: const Text('Open'),
            ),
            ...actions,
          ],
        ),
      ],
    ),
  );
}

/// "Asked 28 Dec 2026, 3 times, with Claude Code", with what is known of it.
String _asked(SavedQuestion question) {
  final at = question.askedAt;
  final app = question.app;
  return [
    at == null
        ? 'Asked'
        : 'Asked ${DateFormat('d MMM y').format(at.toLocal())}',
    if (question.times > 1) '${question.times} times',
    if (app != null) 'with $app',
  ].join(', ');
}

/// The fixed days it was asked for, or null.
String? _dates(SavedQuestion question) {
  final from = question.from;
  final to = question.to;
  if (from == null || to == null) return null;
  return '${formatSavedDay(from)} to ${formatSavedDay(to)}';
}
