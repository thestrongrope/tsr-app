import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/layout/card_columns.dart';
import '../../../core/network/api_client.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/student_rows.dart';
import '../providers/reports_provider.dart';

/// Which rows are on screen; the name is the `show` value in the address. The
/// chips of a section are in the order declared here.
enum RowsView {
  present(RowsSection.sessions, 'Present'),
  absent(RowsSection.sessions, 'Absent'),
  sessions(RowsSection.sessions, 'All'),
  answered(RowsSection.mcqs, 'Answered'),
  unanswered(RowsSection.mcqs, 'Not answered'),
  mcqs(RowsSection.mcqs, 'All'),
  recitation(RowsSection.recitation, 'All'),
  held(RowsSection.taught, 'Held'),
  notConducted(RowsSection.taught, 'Not conducted'),
  taught(RowsSection.taught, 'All');

  const RowsView(this.section, this.label);

  final RowsSection section;
  final String label;
}

enum RowsSection {
  sessions('Sessions'),
  mcqs('MCQs'),
  recitation('Recitation'),
  taught('Sessions taught');

  const RowsSection(this.label);

  final String label;

  /// The chips under the section; none when there is only one list.
  List<RowsView> get views => this == RowsSection.recitation
      ? const []
      : [
          for (final v in RowsView.values)
            if (v.section == this) v,
        ];

  RowsView get all => switch (this) {
    RowsSection.sessions => RowsView.sessions,
    RowsSection.mcqs => RowsView.mcqs,
    RowsSection.recitation => RowsView.recitation,
    RowsSection.taught => RowsView.taught,
  };

  /// Whether the list starts at the joining day. Recitation and sessions
  /// taught cover any class, over the whole period.
  bool get fromJoining =>
      this == RowsSection.sessions || this == RowsSection.mcqs;

  /// Whether [data] carries this list at all.
  bool isIn(StudentRows data) => switch (this) {
    RowsSection.sessions || RowsSection.mcqs => true,
    RowsSection.recitation => data.recited != null,
    RowsSection.taught => data.taught != null,
  };
}

/// The rows [view] shows, one card each.
List<({String title, List<String> lines})> _cards(
  StudentRows data,
  RowsView view,
) => switch (view.section) {
  RowsSection.sessions => [
    for (final s in data.sessions)
      if (view == RowsView.sessions || s.present == (view == RowsView.present))
        (
          title: s.date,
          lines: [
            s.present ? 'Present' : 'Absent',
            if (s.recitation != 0) 'Recitation ${s.recitation}',
          ],
        ),
  ],
  RowsSection.mcqs => [
    for (final q in data.mcqs)
      if (view == RowsView.mcqs || q.answered == (view == RowsView.answered))
        (
          title: q.name,
          lines: [
            if (q.topic.isNotEmpty) q.topic,
            if (q.publishedOn.isNotEmpty) 'Published ${q.publishedOn}',
            '${q.correct} of ${q.questions} correct'
                '${q.answered ? '' : ' · Not answered'}',
          ],
        ),
  ],
  RowsSection.recitation => [
    for (final r in data.recited ?? const <RecitedRow>[])
      (title: r.date, lines: ['${r.className} · Recitation ${r.recitation}']),
  ],
  RowsSection.taught => [
    for (final t in data.taught ?? const <TaughtRow>[])
      if (view == RowsView.taught || t.held == (view == RowsView.held))
        (title: t.date, lines: [_taughtLine(t)]),
  ],
};

String _taughtLine(TaughtRow row) {
  if (row.held) return row.className;
  final reason = row.reason ?? '';
  final missed = reason.isEmpty ? 'Not conducted' : 'Not conducted: $reason';
  return '${row.className} · $missed';
}

String _date(DateTime d) =>
    '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// One student's sessions and MCQs in one class (416): the rows behind the
/// figures of Student performance and Student matrix. The period and the filter
/// live in the address, so a reload keeps them. The server decides who may see
/// which rows.
class StudentRowsScreen extends ConsumerWidget {
  const StudentRowsScreen({super.key, required this.query, required this.view});

  /// From the address of either child page. A missing period is left to the
  /// server, and a class id that is not a number is one it refuses.
  factory StudentRowsScreen.fromRoute(
    StudentRowsSource source,
    GoRouterState state,
  ) {
    final params = state.uri.queryParameters;
    return StudentRowsScreen(
      query: (
        source: source,
        token: state.pathParameters['token'] ?? '',
        classId: int.tryParse(state.pathParameters['classId'] ?? '') ?? 0,
        gender: int.tryParse(params['gender'] ?? ''),
        from: params['from'],
        to: params['to'],
      ),
      view: RowsView.values.asNameMap()[params['show']] ?? RowsView.sessions,
    );
  }

  final StudentRowsQuery query;
  final RowsView view;

  /// The same page with [changes] in its address.
  void _show(BuildContext context, Map<String, String> changes) {
    final uri = GoRouterState.of(context).uri;
    context.replace(
      uri
          .replace(queryParameters: {...uri.queryParameters, ...changes})
          .toString(),
    );
  }

  Future<void> _pickDates(
    BuildContext context,
    String? from,
    String? to,
  ) async {
    final start = DateTime.tryParse(from ?? '');
    final end = DateTime.tryParse(to ?? '');
    final today = DateUtils.dateOnly(DateTime.now());
    final shown = start != null && end != null && !end.isBefore(start)
        ? DateTimeRange(start: start, end: end)
        : null;
    // The picker refuses a range outside its limits; the server's days and a
    // typed address can both fall outside the usual ones.
    var first = DateTime(2021, 11);
    var last = today;
    if (shown != null && shown.start.isBefore(first)) first = shown.start;
    if (shown != null && shown.end.isAfter(last)) last = shown.end;
    final range = await showDateRangePicker(
      context: context,
      firstDate: first,
      lastDate: last,
      initialDateRange: shown,
    );
    if (range == null || !context.mounted) return;
    _show(context, {'from': _date(range.start), 'to': _date(range.end)});
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final rows = ref.watch(studentRowsProvider(query));
    final data = rows.asData?.value;
    // The days the server counted, once it has answered.
    final from = data?.from ?? query.from;
    final to = data?.to ?? query.to;

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: const Text('Sessions and MCQs')),
      body: ListView(
        padding: withTabBarInset(context, const EdgeInsets.all(16)),
        children: [
          OutlinedButton.icon(
            onPressed: () => _pickDates(context, from, to),
            icon: const Icon(Icons.date_range),
            label: Text(
              from == null || to == null ? 'Choose dates' : '$from to $to',
            ),
          ),
          const SizedBox(height: 12),
          ...rows.when(
            loading: () => [
              const Padding(
                padding: EdgeInsets.all(24),
                child: Center(child: CircularProgressIndicator()),
              ),
            ],
            error: (error, _) => _error(ref, error),
            data: (data) => _body(context, data),
          ),
        ],
      ),
    );
  }

  List<Widget> _error(WidgetRef ref, Object error) => [
    // A refusal says what to do (a shorter period, no such student).
    Text(
      error is ApiException && const [404, 422].contains(error.statusCode)
          ? error.message
          : 'The rows could not be loaded.',
    ),
    const SizedBox(height: 12),
    Align(
      alignment: Alignment.centerLeft,
      child: ElevatedButton(
        onPressed: () => ref.invalidate(studentRowsProvider(query)),
        child: const Text('Try again'),
      ),
    ),
  ];

  List<Widget> _body(BuildContext context, StudentRows data) {
    final textTheme = Theme.of(context).textTheme;
    final muted = textTheme.bodySmall?.copyWith(color: AppTheme.mediumText);
    final shown = view.section.isIn(data) ? view : RowsView.sessions;
    final cards = _cards(data, shown);

    return [
      Text(
        data.name,
        style: textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold),
      ),
      Text('#${data.token} · ${data.className} · ${data.level}', style: muted),
      // `YYYY-MM-DD` sorts as text.
      if (shown.section.fromJoining &&
          data.countedFrom.compareTo(data.from) > 0)
        Text(
          'Counted from ${data.countedFrom}, when the student joined the class',
          style: muted,
        ),
      const SizedBox(height: 12),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          for (final section in RowsSection.values)
            if (section.isIn(data))
              ChoiceChip(
                label: Text(section.label),
                selected: section == shown.section,
                onSelected: (_) => _show(context, {'show': section.all.name}),
              ),
        ],
      ),
      const SizedBox(height: 8),
      Wrap(
        spacing: 8,
        runSpacing: 8,
        children: [
          for (final v in shown.section.views)
            ChoiceChip(
              label: Text('${v.label} ${_cards(data, v).length}'),
              selected: v == shown,
              onSelected: (_) => _show(context, {'show': v.name}),
            ),
        ],
      ),
      const SizedBox(height: 12),
      if (cards.isEmpty)
        const Text('Nothing to show for this period.')
      else
        CardColumns(
          children: [
            for (final card in cards)
              Card(
                margin: const EdgeInsets.only(bottom: 8),
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        card.title,
                        style: textTheme.titleSmall?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                      for (final line in card.lines) Text(line, style: muted),
                    ],
                  ),
                ),
              ),
          ],
        ),
    ];
  }
}
