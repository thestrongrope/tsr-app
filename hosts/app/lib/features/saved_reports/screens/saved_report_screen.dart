import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/width_class.dart';
import '../../../core/network/api_client.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../../reports/providers/reports_provider.dart';
import '../../reports/widgets/level_filter.dart';
import '../../reports/widgets/report_dates.dart';
import '../../reports/widgets/report_search.dart';
import '../models/saved_report.dart';
import '../providers/report_make_provider.dart';
import '../providers/saved_reports_provider.dart';
import '../repositories/saved_reports_repository.dart';
import '../widgets/saved_failure.dart';
import '../widgets/saved_table.dart';
import '../widgets/saved_weeks.dart';
import '../widgets/teacher_message.dart';

/// What a maker does with a report (526).
enum _MakerAction { change, copy, share, stopSharing, delete }

/// How long the typing has to stop before a class search is sent.
const _searchPause = Duration(milliseconds: 500);

/// One saved report (452): it draws what the server describes, and the
/// server applies the filters.
class SavedReportScreen extends ConsumerStatefulWidget {
  /// Keyed by the report, so that going from one to another starts afresh:
  /// their filters and dates are not each other's.
  SavedReportScreen({
    required this.reportKey,
    this.gender,
    this.level,
    this.country,
    this.city,
    this.search,
    this.from,
    this.to,
  }) : super(key: ValueKey(reportKey));

  final String reportKey;

  /// The filters and days of a run being opened again (621), to start with.
  final int? gender;
  final String? level;
  final String? country;
  final String? city;
  final String? search;
  final String? from;
  final String? to;

  @override
  ConsumerState<SavedReportScreen> createState() => _SavedReportScreenState();
}

class _SavedReportScreenState extends ConsumerState<SavedReportScreen> {
  late int? _gender = widget.gender;
  late String? _level = widget.level;
  late String? _country = widget.country;
  late String? _city = widget.city;
  // The days chosen; none asks for the server's own.
  late String? _from = widget.from;
  late String? _to = widget.to;
  late String _search = widget.search ?? '';
  Timer? _typing;

  /// False once a filter, a date or the search was changed here (621).
  bool _opened = true;

  /// How often the filters were cleared: it renews the search box.
  int _cleared = 0;
  bool _sharing = false;

  /// The last answer's title and filters, so the choices stay on screen while
  /// the next answer loads or is refused.
  String? _title;
  SavedFilters? _choices;
  SavedMade? _made;

  SavedReportQuery get _query => (
    reportKey: widget.reportKey,
    gender: _gender,
    level: _level,
    search: _search,
    country: _country,
    city: _city,
    from: _from,
    to: _to,
    opened: _opened,
  );

  @override
  void dispose() {
    _typing?.cancel();
    super.dispose();
  }

  void _onSearch(String value) {
    _typing?.cancel();
    _typing = Timer(_searchPause, () => _change(() => _search = value.trim()));
  }

  /// A filter the person set. One that leaves all as it was is no change.
  void _change(VoidCallback apply) => setState(() {
    final before = _query;
    apply();
    if (_query == before) return;
    // An opening that was refused made no run: the next one still opens it.
    final refused =
        _choices == null && ref.read(savedReportProvider(before)).hasError;
    if (!refused) _opened = false;
  });

  bool get _filtered =>
      _gender != null ||
      _level != null ||
      _country != null ||
      _city != null ||
      _from != null ||
      _to != null ||
      _search.isNotEmpty;

  void _clearFilters() {
    _typing?.cancel();
    _change(() {
      _gender = null;
      _level = null;
      _country = null;
      _city = null;
      _from = null;
      _to = null;
      _search = '';
      _cleared++;
    });
  }

  Future<void> _pickDates(SavedPeriod shown) async {
    final days = await pickReportDates(context, shown.from, shown.to);
    if (days == null || !mounted) return;
    _change(() {
      _from = days.from;
      _to = days.to;
    });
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
          country: report.filters.country.value,
          city: report.filters.city.value,
          from: _changeable(report.filters)?.from,
          to: _changeable(report.filters)?.to,
          opened: false,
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

  Future<void> _act(_MakerAction action) async {
    switch (action) {
      case _MakerAction.change:
        await context.push(
          AppRoutes.adminMakeReportPath(change: widget.reportKey),
        );
      case _MakerAction.copy:
        await context.push(
          AppRoutes.adminMakeReportPath(copy: widget.reportKey),
        );
      case _MakerAction.share:
        await _confirmed(
          title: 'Share with staff?',
          text:
              'Everyone who may read reports will see it in their list, with '
              'your name. Each of them sees only their own classes.',
          button: 'Share',
          done: 'The report is shared.',
          run: (reports) => reports.setShared(widget.reportKey, shared: true),
        );
      case _MakerAction.stopSharing:
        await _confirmed(
          title: 'Stop sharing?',
          text: 'Only the person who made it will still see it.',
          button: 'Stop sharing',
          done: 'The report is no longer shared.',
          run: (reports) => reports.setShared(widget.reportKey, shared: false),
          // Someone else's report is then no longer theirs to open.
          leave: !(_made?.canChange ?? false),
        );
      case _MakerAction.delete:
        await _confirmed(
          title: 'Delete this report?',
          text: _made?.shared ?? false
              ? 'It is deleted for everyone it is shared with. This cannot be '
                    'undone.'
              : 'This cannot be undone.',
          button: 'Delete',
          done: 'The report is deleted.',
          run: (reports) => reports.remove(widget.reportKey),
          leave: true,
        );
    }
  }

  /// Asks, does it, then shows the report again or, with [leave], the list.
  Future<void> _confirmed({
    required String title,
    required String text,
    required String button,
    required String done,
    required Future<void> Function(SavedReportsRepository reports) run,
    bool leave = false,
  }) async {
    final yes = await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        title: Text(title),
        content: Text(text),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialog).pop(false),
            child: const Text('Cancel'),
          ),
          TextButton(
            onPressed: () => Navigator.of(dialog).pop(true),
            child: Text(button),
          ),
        ],
      ),
    );
    if (yes != true || !mounted) return;
    try {
      await run(ref.read(savedReportsRepositoryProvider));
    } catch (e) {
      if (mounted) {
        AppSnackBar.showError(
          context,
          message: savedFailureText(e, 'That did not work. Please try again.'),
        );
      }
      return;
    }
    if (!mounted) return;
    ref.invalidate(savedReportListProvider);
    AppSnackBar.showSuccess(context, message: done);
    if (!leave) {
      ref.invalidate(savedReportProvider);
    } else if (context.canPop()) {
      context.pop();
    } else {
      context.go(AppRoutes.adminReports);
    }
  }

  @override
  Widget build(BuildContext context) {
    final report = ref.watch(savedReportProvider(_query));
    final shown = report.asData?.value;
    _title = shown?.title ?? _title;
    _choices = shown?.filters ?? _choices;
    _made = shown?.made ?? _made;
    final actions = _actionsFor(shown);
    final canShare =
        ref.watch(capabilitiesProvider).canReadReports &&
        shown != null &&
        shown.rows.isNotEmpty;

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(_title ?? 'Report'),
        actions: [
          IconButton(
            tooltip: 'Refresh',
            icon: const Icon(Icons.refresh),
            onPressed: () => ref.invalidate(savedReportProvider(_query)),
          ),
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
          if (actions.isNotEmpty)
            PopupMenuButton<_MakerAction>(
              tooltip: 'More',
              onSelected: _act,
              itemBuilder: (_) => [
                for (final (action, label) in actions)
                  PopupMenuItem(value: action, child: Text(label)),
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
            // The answer on screen stays while a newer one is fetched.
            if (report.isLoading && shown != null)
              const LinearProgressIndicator(
                semanticsLabel: 'Refreshing the report',
              ),
            ..._controls(_periodInForce(shown)),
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
                // A run's filter may be one the reader may no longer ask.
                if (_choices == null && _filtered && _isRefusedFilter(error))
                  Align(
                    alignment: Alignment.centerLeft,
                    child: TextButton(
                      onPressed: _clearFilters,
                      child: const Text('Clear the filters and run again'),
                    ),
                  ),
              ],
              data: _body,
            ),
          ],
        ),
      ),
    );
  }

  List<(_MakerAction, String)> _actionsFor(SavedReport? shown) {
    final made = shown?.made;
    final mayShare = ref.watch(capabilitiesProvider).canShareReports;
    return [
      if (made?.canChange ?? false) (_MakerAction.change, 'Change'),
      if (shown?.canCopy ?? false) (_MakerAction.copy, 'Make a copy'),
      if (made != null && !made.shared && made.canChange && mayShare)
        (_MakerAction.share, 'Share with staff'),
      if (made != null && made.shared && made.canRemove)
        (_MakerAction.stopSharing, 'Stop sharing'),
      if (made?.canRemove ?? false) (_MakerAction.delete, 'Delete'),
    ];
  }

  /// The answer's period. While one loads or is refused: the days picked, so
  /// they can still be changed, else the last answer's.
  SavedPeriod? _periodInForce(SavedReport? shown) {
    if (shown != null) return shown.filters.period;
    final from = _from;
    final to = _to;
    if (from == null || to == null) return _choices?.period;
    return SavedPeriod(from: from, to: to, canChange: true);
  }

  /// Keyed, so the search box keeps its state when choices appear above it.
  List<Widget> _controls(SavedPeriod? period) {
    final choices = _choices;
    return [
      if (choices != null && choices.genderChoices.length > 1)
        Padding(
          key: const ValueKey('gender'),
          padding: const EdgeInsets.only(bottom: 12),
          child: SegmentedButton<int>(
            segments: [
              for (final g in choices.genderChoices)
                ButtonSegment(value: g, label: Text(savedGenderName(g))),
            ],
            selected: {_gender ?? choices.gender},
            // The other gender may not have the chosen level.
            onSelectionChanged: (choice) => _change(() {
              _gender = choice.first;
              _level = null;
              _country = null;
              _city = null;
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
            onChanged: (level) => _change(() => _level = level),
          ),
        ),
      if (period != null)
        Padding(
          key: const ValueKey('period'),
          padding: const EdgeInsets.only(bottom: 12),
          child: Align(
            alignment: Alignment.centerLeft,
            child: _periodControl(period),
          ),
        ),
      if (choices != null && choices.country.choices.isNotEmpty)
        _placeFilter(
          'Country',
          choices.country.choices,
          _country,
          (country) => _change(() => _country = country),
        ),
      if (choices != null && choices.city.choices.isNotEmpty)
        _placeFilter(
          'City',
          choices.city.choices,
          _city,
          (city) => _change(() => _city = city),
        ),
      Padding(
        key: const ValueKey('search'),
        padding: const EdgeInsets.only(bottom: 12),
        child: ReportSearchField(
          key: ValueKey(_cleared),
          hint: 'Search classes',
          initial: _search,
          onChanged: _onSearch,
        ),
      ),
    ];
  }

  /// A button where the days may be changed, otherwise the days as text.
  Widget _periodControl(SavedPeriod period) {
    final days =
        '${formatSavedDay(period.from)} to ${formatSavedDay(period.to)}';
    if (!period.canChange) return Text(days);
    return Tooltip(
      message: 'Change the dates',
      child: OutlinedButton.icon(
        onPressed: () => _pickDates(period),
        icon: const Icon(Icons.date_range),
        label: Text(days),
      ),
    );
  }

  Widget _placeFilter(
    String label,
    List<String> choices,
    String? selected,
    ValueChanged<String?> onChanged,
  ) => Padding(
    key: ValueKey(label),
    padding: const EdgeInsets.only(bottom: 12),
    child: DropdownButtonFormField<String?>(
      initialValue: selected,
      isExpanded: true,
      decoration: InputDecoration(labelText: label),
      items: [
        const DropdownMenuItem(child: Text('All')),
        // A later answer may no longer offer the choice in force; a dropdown
        // must still hold it.
        for (final choice in {...choices, ?selected})
          DropdownMenuItem(value: choice, child: Text(choice)),
      ],
      onChanged: onChanged,
    ),
  );

  List<Widget> _body(SavedReport report) {
    final filters = report.filters;
    final rules = [
      for (final c in report.columns)
        if (c.rule != null) c,
    ];
    final inForce = [
      savedGenderName(filters.gender),
      filters.level ?? 'All levels',
      ?filters.country.value,
      ?filters.city.value,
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
      // Who made it; a ready-made report's line is on its card.
      if (report.made != null) Text(report.description),
      Text(
        report.scopeNote,
        style: Theme.of(
          context,
        ).textTheme.bodySmall?.copyWith(color: AppTheme.mediumText),
      ),
      const SizedBox(height: 12),
      if (report.rows.isEmpty)
        const Text('There is nothing to show.')
      else if (report.byWeeks)
        SavedWeeks(report: report)
      else
        SavedTable(
          columns: report.columns,
          rows: [for (final r in report.rows) r.cells],
          action: _messageAction(report),
          onOpen: (row, column) => context.push(
            AppRoutes.adminSavedReportRows(
              widget.reportKey,
              report.rows[row].id,
              figure: column.key,
              gender: filters.gender,
              level: filters.level,
              search: filters.search,
              country: filters.country.value,
              city: filters.city.value,
              from: _changeable(filters)?.from,
              to: _changeable(filters)?.to,
            ),
          ),
        ),
    ];
  }

  /// Null when no row has a button or an opening to show.
  Widget Function(int row)? _messageAction(SavedReport report) {
    final any = report.rows.any(
      (r) => r.message?.canOpen == true || r.message?.openedAt != null,
    );
    if (!any) return null;
    final wide = isWideLayout(context, ref);
    return (index) {
      final row = report.rows[index];
      final message = row.message;
      if (message == null) return const SizedBox.shrink();
      return TeacherMessageAction(
        message: message,
        oneLine: wide,
        rowName: report.columns.first.format(row.cells.first),
        onPressed: () => _writeToTeacher(report.filters, row.id),
      );
    };
  }

  void _writeToTeacher(SavedFilters filters, int id) {
    showDialog<void>(
      context: context,
      barrierDismissible: false,
      builder: (_) => TeacherMessageDialog(
        request: (
          reportKey: widget.reportKey,
          id: id,
          gender: filters.gender,
          from: _changeable(filters)?.from,
          to: _changeable(filters)?.to,
          open: false,
        ),
        // The row then says who opened it.
        onOpened: () {
          if (mounted) ref.invalidate(savedReportProvider(_query));
        },
      ),
    );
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

bool _isRefusedFilter(Object error) =>
    error is ApiException && error.statusCode == 422;

/// The period to send with the rows and the file: none for a fixed one.
SavedPeriod? _changeable(SavedFilters filters) {
  final period = filters.period;
  return period != null && period.canChange ? period : null;
}
