import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/permissions/capabilities.dart';
import '../../../core/permissions/capabilities_manage.dart';
import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../models/summary_report.dart';
import '../providers/reports_provider.dart';
import '../widgets/figure_link.dart';
import '../widgets/level_filter.dart';
import '../widgets/month_range.dart';
import '../widgets/report_search.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import 'class_sessions_screen.dart';

/// The class summary (#570), the mobile counterpart of the web's
/// class_reports_summary_*.php: each class rolled up over a period, opening on
/// the last three months. The server decides which classes the user may see.
class SummaryReportScreen extends ConsumerStatefulWidget {
  const SummaryReportScreen({super.key});

  @override
  ConsumerState<SummaryReportScreen> createState() =>
      _SummaryReportScreenState();
}

class _SummaryReportScreenState extends ConsumerState<SummaryReportScreen> {
  /// The current month and the 23 before it, newest first.
  late final List<String> _months = lastMonths(24);

  int? _gender;
  // Three months back to now, as the web page opens.
  late String _from = _months[3];
  late String _to = _months.first;
  String? _level;
  String _search = '';
  bool _sharing = false;

  SummaryQuery get _query => (gender: _gender, from: _from, to: _to);

  void _setFrom(String month) => setState(() {
    _from = month;
    if (monthKey(_to) < monthKey(month)) _to = month;
  });

  void _setTo(String month) => setState(() {
    _to = month;
    if (monthKey(_from) > monthKey(month)) _from = month;
  });

  /// Shares the period on screen, narrowed to the level chosen.
  Future<void> _share(SummaryReport data, ReportFormat format) async {
    setState(() => _sharing = true);
    try {
      await ref.read(shareSummaryProvider)(
        (gender: data.gender, from: _from, to: _to),
        _level,
        format,
      );
    } catch (_) {
      if (mounted) {
        AppSnackBar.showError(
          context,
          message: 'The file could not be prepared. Please try again.',
        );
      }
    } finally {
      if (mounted) setState(() => _sharing = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final capabilities = ref.watch(capabilitiesProvider);
    // Only someone who reaches both genders chooses; everyone else is pinned.
    final choosesGender = capabilities.choosesReportsGender;
    final report = ref.watch(summaryReportProvider(_query));

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: const Text('Class summary'),
        actions: [
          if (report.asData case AsyncData(:final value))
            PopupMenuButton<ReportFormat>(
              tooltip: 'Share',
              icon: const Icon(Icons.ios_share),
              enabled: !_sharing,
              onSelected: (format) => _share(value, format),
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
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          if (choosesGender) ...[
            SegmentedButton<int>(
              segments: const [
                ButtonSegment(value: 1, label: Text('Gents')),
                ButtonSegment(value: 2, label: Text('Ladies')),
              ],
              selected: {_gender ?? report.asData?.value.gender ?? 1},
              onSelectionChanged: (choice) => setState(() {
                _gender = choice.first;
                _level = null;
              }),
            ),
            const SizedBox(height: 12),
          ],
          Row(
            children: [
              Expanded(
                child: MonthDropdown(
                  label: 'From',
                  value: _from,
                  months: _months,
                  onChanged: _setFrom,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: MonthDropdown(
                  label: 'To',
                  value: _to,
                  months: _months,
                  onChanged: _setTo,
                ),
              ),
            ],
          ),
          const SizedBox(height: 12),
          ReportSearchField(
            hint: 'Search classes',
            onChanged: (value) => setState(() => _search = value),
          ),
          const SizedBox(height: 12),
          ...report.when(
            loading: () => [
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            ],
            error: (_, _) => [
              const Text('The report could not be loaded.'),
              const SizedBox(height: 12),
              Align(
                alignment: Alignment.centerLeft,
                child: ElevatedButton(
                  onPressed: () =>
                      ref.invalidate(summaryReportProvider(_query)),
                  child: const Text('Try again'),
                ),
              ),
            ],
            data: _body,
          ),
        ],
      ),
    );
  }

  List<Widget> _body(SummaryReport data) {
    final from = data.periodFrom;
    final to = data.periodTo;
    final counted = [
      if (from != null && to != null) ...[
        Text('Counted: $from to $to (whole weeks)'),
        const SizedBox(height: 12),
      ],
    ];
    if (!data.hasSessions) {
      return [
        ...counted,
        const Text('No sessions were recorded in this period.'),
      ];
    }
    final classes = [
      for (final c in data.classes)
        if ((_level == null || c.level == _level) &&
            matchesSearch(_search, [c.className, c.teacher]))
          c,
    ];

    return [
      ...counted,
      if (data.levels.length > 1) ...[
        LevelFilter(
          levels: data.levels,
          selected: _level,
          onChanged: (level) => setState(() => _level = level),
        ),
        const SizedBox(height: 12),
      ],
      if (classes.isEmpty)
        Text(
          _search.trim().isEmpty
              ? 'No classes for this level.'
              : 'No classes match your search.',
        )
      else
        CardColumns(
          children: [
            for (final c in classes) _ClassCard(summary: c, from: from, to: to),
          ],
        ),
    ];
  }
}

class _ClassCard extends StatelessWidget {
  const _ClassCard({
    required this.summary,
    required this.from,
    required this.to,
  });

  final SummaryClass summary;

  /// The days the report counted; null from a server that does not say.
  final String? from;
  final String? to;

  String get _name => '${summary.className} · ${summary.level}';

  /// Opens the class's sessions of the report's days, narrowed to [view]; null,
  /// so the figure is plain, when it counts none or the days are unknown.
  VoidCallback? _opens(BuildContext context, SessionsView view, int figure) {
    final first = from;
    final last = to;
    if (first == null || last == null || figure <= 0) return null;
    return () => context.push(
      AppRoutes.classSessionsPath(
        summary.classId,
        from: first,
        to: last,
        show: view.value,
      ),
      extra: _name,
    );
  }

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    final muted = textTheme.bodySmall?.copyWith(color: AppTheme.mediumText);
    final subjects = summary.subjects;

    FigureLink figure(
      String text,
      SessionsView view,
      int value, {
      TextStyle? style,
    }) => FigureLink(text, style: style, onTap: _opens(context, view, value));

    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              _name,
              style: textTheme.titleSmall?.copyWith(
                fontWeight: FontWeight.bold,
              ),
            ),
            if (summary.teacher.isNotEmpty) Text(summary.teacher, style: muted),
            const SizedBox(height: 8),
            _Figures([
              figure(
                'Conduction ${summary.percentConduction}%',
                SessionsView.conducted,
                summary.percentConduction,
              ),
              const Text('·'),
              figure(
                'Attendance ${summary.percentAttendance}%',
                SessionsView.conducted,
                summary.percentAttendance,
              ),
            ]),
            _Figures([
              figure(
                'Conducted ${summary.conducted}',
                SessionsView.conducted,
                summary.conducted,
                style: muted,
              ),
              // Made up of the figures beside it, so it has no rows of its own.
              FigureLink('of ${summary.expected}', style: muted),
              Text('·', style: muted),
              figure(
                '${summary.notFilled} not filled',
                SessionsView.notFilled,
                summary.notFilled,
                style: muted,
              ),
              Text('·', style: muted),
              figure(
                '${summary.notConducted} not conducted',
                SessionsView.notConducted,
                summary.notConducted,
                style: muted,
              ),
            ]),
            _Figures([
              figure(
                'Avg ${summary.avgStudents} students',
                SessionsView.conducted,
                summary.avgStudents,
                style: muted,
              ),
              Text('·', style: muted),
              figure(
                '${summary.avgDuration} min',
                SessionsView.timed,
                summary.avgDuration,
                style: muted,
              ),
            ]),
            if (subjects != null) ...[
              const SizedBox(height: 8),
              _Figures([
                for (final (view, taught) in [
                  (SessionsView.arabic, subjects.arabic),
                  (SessionsView.aqaed, subjects.aqaed),
                  (SessionsView.ahkam, subjects.ahkam),
                  (SessionsView.akhlaq, subjects.akhlaq),
                  (SessionsView.other, subjects.other),
                ])
                  figure(
                    '${view.label} ${taught.count} (${taught.percent}%)',
                    view,
                    taught.count,
                    style: muted,
                  ),
              ]),
            ],
          ],
        ),
      ),
    );
  }
}

/// A line of figures that wraps where the card is too narrow for it.
class _Figures extends StatelessWidget {
  const _Figures(this.children);

  final List<Widget> children;

  @override
  Widget build(BuildContext context) => Wrap(
    spacing: 8,
    crossAxisAlignment: WrapCrossAlignment.center,
    children: children,
  );
}
