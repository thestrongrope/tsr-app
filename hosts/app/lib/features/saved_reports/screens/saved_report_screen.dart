import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../reports/providers/reports_provider.dart';
import '../../reports/widgets/level_filter.dart';
import '../../reports/widgets/report_search.dart';
import '../models/saved_report.dart';
import '../providers/saved_reports_provider.dart';
import '../widgets/saved_failure.dart';
import '../widgets/saved_table.dart';

/// How long the typing has to stop before a class search is sent.
const _searchPause = Duration(milliseconds: 500);

/// One saved report (452): it draws what the server describes, and the
/// server applies the filters.
class SavedReportScreen extends ConsumerStatefulWidget {
  const SavedReportScreen({super.key, required this.reportKey});

  final String reportKey;

  @override
  ConsumerState<SavedReportScreen> createState() => _SavedReportScreenState();
}

class _SavedReportScreenState extends ConsumerState<SavedReportScreen> {
  int? _gender;
  String? _level;
  String _search = '';
  Timer? _typing;
  bool _sharing = false;

  /// The last answer's title and filters, so the choices stay on screen while
  /// the next answer loads or is refused.
  String? _title;
  SavedFilters? _choices;

  SavedReportQuery get _query => (
    reportKey: widget.reportKey,
    gender: _gender,
    level: _level,
    search: _search,
  );

  @override
  void dispose() {
    _typing?.cancel();
    super.dispose();
  }

  void _onSearch(String value) {
    _typing?.cancel();
    _typing = Timer(_searchPause, () => setState(() => _search = value.trim()));
  }

  /// Shares the file with the filters of the answer on screen.
  Future<void> _share(SavedReport report, ReportFormat format) async {
    setState(() => _sharing = true);
    try {
      await ref.read(shareSavedReportProvider)(
        (
          reportKey: widget.reportKey,
          gender: report.filters.gender,
          level: report.filters.level,
          search: report.filters.search ?? '',
        ),
        report.title,
        format,
      );
    } catch (e) {
      if (mounted) {
        AppSnackBar.showError(
          context,
          message: savedFailureText(
            e,
            'The file could not be prepared. Please try again.',
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _sharing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final report = ref.watch(savedReportProvider(_query));
    final shown = report.asData?.value;
    _title = shown?.title ?? _title;
    _choices = shown?.filters ?? _choices;
    final canShare =
        ref.watch(capabilitiesProvider).canReadReports &&
        shown != null &&
        shown.rows.isNotEmpty;

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(_title ?? 'Report'),
        actions: [
          if (canShare)
            PopupMenuButton<ReportFormat>(
              tooltip: 'Share',
              icon: const Icon(Icons.ios_share),
              enabled: !_sharing,
              onSelected: (format) => _share(shown, format),
              itemBuilder: (_) => const [
                PopupMenuItem(
                  value: ReportFormat.xlsx,
                  child: Text('Share as Excel'),
                ),
                PopupMenuItem(
                  value: ReportFormat.pdf,
                  child: Text('Share as PDF'),
                ),
              ],
            ),
        ],
      ),
      // Not a lazy list: the search box must keep its text when scrolled away.
      body: SingleChildScrollView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            ..._controls(),
            ...report.when(
              loading: () => [
                const Padding(
                  padding: EdgeInsets.all(24),
                  child: Center(child: CircularProgressIndicator()),
                ),
              ],
              error: (error, _) => [
                SavedFailure(
                  error: error,
                  fallback: 'The report could not be loaded.',
                  onRetry: () => ref.invalidate(savedReportProvider(_query)),
                ),
              ],
              data: _body,
            ),
          ],
        ),
      ),
    );
  }

  /// Keyed, so the search box keeps its state when choices appear above it.
  List<Widget> _controls() {
    final choices = _choices;
    return [
      if (choices != null && choices.genderChoices.length > 1)
        Padding(
          key: const ValueKey('gender'),
          padding: const EdgeInsets.only(bottom: 12),
          child: SegmentedButton<int>(
            segments: [
              for (final g in choices.genderChoices)
                ButtonSegment(value: g, label: Text(_genderName(g))),
            ],
            selected: {_gender ?? choices.gender},
            // The other gender may not have the chosen level.
            onSelectionChanged: (choice) => setState(() {
              _gender = choice.first;
              _level = null;
            }),
          ),
        ),
      if (choices != null && choices.levelChoices.isNotEmpty)
        Padding(
          key: const ValueKey('level'),
          padding: const EdgeInsets.only(bottom: 12),
          child: LevelFilter(
            levels: choices.levelChoices,
            selected: _level,
            onChanged: (level) => setState(() => _level = level),
          ),
        ),
      Padding(
        key: const ValueKey('search'),
        padding: const EdgeInsets.only(bottom: 12),
        child: ReportSearchField(hint: 'Search classes', onChanged: _onSearch),
      ),
    ];
  }

  List<Widget> _body(SavedReport report) {
    final filters = report.filters;
    final rules = [
      for (final c in report.columns)
        if (c.rule != null) c,
    ];
    final inForce = [
      _genderName(filters.gender),
      filters.level ?? 'All levels',
      if (filters.search != null) 'search "${filters.search}"',
    ].join(' · ');

    return [
      Row(
        children: [
          Expanded(child: Text(inForce)),
          if (rules.isNotEmpty)
            IconButton(
              tooltip: 'How the figures are worked out',
              icon: const Icon(Icons.info_outline),
              onPressed: () => _showRules(rules),
            ),
        ],
      ),
      Text(
        report.scopeNote,
        style: Theme.of(
          context,
        ).textTheme.bodySmall?.copyWith(color: AppTheme.mediumText),
      ),
      const SizedBox(height: 12),
      if (report.rows.isEmpty)
        const Text('There is nothing to show.')
      else
        SavedTable(
          columns: report.columns,
          rows: [for (final r in report.rows) r.cells],
          onOpen: (row, column) => context.push(
            AppRoutes.adminSavedReportRows(
              widget.reportKey,
              report.rows[row].id,
              figure: column.key,
              gender: filters.gender,
            ),
          ),
        ),
    ];
  }

  void _showRules(List<SavedColumn> columns) {
    showDialog<void>(
      context: context,
      builder: (dialog) => AlertDialog(
        title: const Text('How the figures are worked out'),
        content: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              for (final c in columns) ...[
                Text(
                  c.label,
                  style: const TextStyle(fontWeight: FontWeight.bold),
                ),
                Text(c.rule!),
                const SizedBox(height: 8),
              ],
            ],
          ),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialog).pop(),
            child: const Text('Close'),
          ),
        ],
      ),
    );
  }
}

/// As the server reads it: 2 is ladies, anything else gents.
String _genderName(int gender) => gender == 2 ? 'Ladies' : 'Gents';
