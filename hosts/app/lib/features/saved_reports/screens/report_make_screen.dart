import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/router/route_config.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/app_snackbar.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/report_draft.dart';
import '../models/saved_report.dart';
import '../providers/report_make_provider.dart';
import '../providers/saved_reports_provider.dart';
import '../widgets/condition_dialog.dart';
import '../widgets/saved_failure.dart';
import '../widgets/saved_table.dart';

const _shortestTitle = 3;
const _longestTitle = 80;

/// How many rows the preview draws.
const _previewRows = 20;

/// Makes a report (526): a new one, a change of the report [change], or a new
/// one that starts as [copy]. The server works out the preview and the report.
class ReportMakeScreen extends ConsumerWidget {
  const ReportMakeScreen({super.key, this.change, this.copy});

  final String? change;
  final String? copy;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final from = change ?? copy;
    final figures = ref.watch(reportFiguresProvider);
    final start = from == null
        ? const AsyncData(ReportDraft())
        : ref.watch(reportDraftProvider(from));
    final error = figures.error ?? start.error;
    final offered = figures.asData?.value;
    final draft = start.asData?.value;

    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(
        title: Text(change == null ? 'Make a report' : 'Change the report'),
      ),
      body: error != null
          ? Padding(
              padding: const EdgeInsets.all(16),
              child: SavedFailure(
                error: error,
                fallback: 'The form could not be loaded.',
                onRetry: () {
                  ref.invalidate(reportFiguresProvider);
                  if (from != null) ref.invalidate(reportDraftProvider(from));
                },
              ),
            )
          : offered == null || draft == null
          ? const Center(child: CircularProgressIndicator())
          : _Form(
              figures: offered,
              start: copy == null || change != null
                  ? draft
                  : draft.copyWith(title: _copyTitle(draft.title)),
              change: change,
            ),
    );
  }
}

String _copyTitle(String title) {
  final copy = 'Copy of $title';
  return copy.length <= _longestTitle ? copy : copy.substring(0, _longestTitle);
}

class _Form extends ConsumerStatefulWidget {
  const _Form({required this.figures, required this.start, this.change});

  final ReportFigures figures;
  final ReportDraft start;
  final String? change;

  @override
  ConsumerState<_Form> createState() => _FormState();
}

class _FormState extends ConsumerState<_Form> {
  late ReportDraft _draft = widget.start;
  late final _title = TextEditingController(text: widget.start.title);
  bool _busy = false;

  /// What the draft shows, until something in it changes.
  SavedReport? _preview;

  /// Why the last preview or save was refused.
  Object? _failure;

  ReportFigures get _figures => widget.figures;

  @override
  void dispose() {
    _title.dispose();
    super.dispose();
  }

  void _change(ReportDraft draft) => setState(() {
    _draft = draft;
    _preview = null;
    _failure = null;
  });

  bool get _hasColumns =>
      _draft.groupBy != null || _draft.shown(_figures).isNotEmpty;

  Future<void> _run(Future<void> Function() work) async {
    setState(() {
      _busy = true;
      _failure = null;
    });
    try {
      await work();
    } catch (e) {
      if (mounted) setState(() => _failure = e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _showPreview() => _run(() async {
    final draft = _draft;
    final report = await ref
        .read(savedReportsRepositoryProvider)
        .preview(draft.toJson(_figures));
    // An answer to an earlier choice is not this draft's.
    if (mounted && identical(draft, _draft)) {
      setState(() => _preview = report);
    }
  });

  Future<void> _save() => _run(() async {
    final key = await ref
        .read(savedReportsRepositoryProvider)
        .save(_draft.toJson(_figures), key: widget.change);
    if (!mounted) return;
    ref.invalidate(savedReportListProvider);
    ref.invalidate(savedReportProvider);
    AppSnackBar.showSuccess(context, message: 'The report is saved.');
    if (widget.change != null && context.canPop()) {
      context.pop();
    } else {
      context.pushReplacement(AppRoutes.adminSavedReportPath(key));
    }
  });

  void _toggle(String key, bool on) => _change(
    _draft.copyWith(
      columns: on
          ? [..._draft.columns, key]
          : [
              for (final c in _draft.columns)
                if (c != key) c,
            ],
    ),
  );

  void _move(int from, int to) {
    final shown = [..._draft.shown(_figures)];
    shown.insert(to, shown.removeAt(from));
    // The class facts a grouping hides are kept, for when it is taken away.
    final hidden = _draft.columns.where((c) => !shown.contains(c));
    _change(_draft.copyWith(columns: [...hidden, ...shown]));
  }

  Future<void> _addCondition(SavedFilters? choices) async {
    final names = {
      'level': choices?.levelChoices ?? const <String>[],
      'country': choices?.country.choices ?? const <String>[],
      'city': choices?.city.choices ?? const <String>[],
    };
    final condition = await askCondition(
      context,
      figures: _figures,
      grouped: _draft.groupBy != null,
      choices: {
        for (final place in _figures.places)
          if (names.containsKey(place)) place: names[place]!,
      },
    );
    if (condition == null || !mounted) return;
    _change(_draft.copyWith(conditions: [..._draft.conditions, condition]));
  }

  @override
  Widget build(BuildContext context) {
    final choices = ref
        .watch(reportChoicesProvider(_draft.gender))
        .asData
        ?.value;
    final titleLength = _draft.title.trim().length;
    final canSave =
        !_busy &&
        _hasColumns &&
        titleLength >= _shortestTitle &&
        titleLength <= _longestTitle;
    final failure = _failure;

    return SingleChildScrollView(
      padding: withTabBarInset(context, const EdgeInsets.all(16)),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextField(
            controller: _title,
            maxLength: _longestTitle,
            decoration: const InputDecoration(
              labelText: 'Title',
              helperText: 'Please leave names of people out of the title.',
            ),
            // The title does not change what the preview shows.
            onChanged: (title) =>
                setState(() => _draft = _draft.copyWith(title: title)),
          ),
          _heading('Rows'),
          _groupBy(),
          _heading('Columns'),
          ..._columnChoices(),
          if (_draft.shown(_figures).length > 1) _order(),
          _heading('Only show rows where'),
          ..._conditions(choices),
          _heading('Order and period'),
          ..._orderAndPeriod(choices),
          const SizedBox(height: 24),
          Wrap(
            spacing: 12,
            runSpacing: 12,
            children: [
              OutlinedButton(
                onPressed: _busy || !_hasColumns ? null : _showPreview,
                child: const Text('Preview'),
              ),
              FilledButton(
                onPressed: canSave ? _save : null,
                child: const Text('Save'),
              ),
            ],
          ),
          if (_busy)
            const Padding(
              padding: EdgeInsets.only(top: 12),
              child: LinearProgressIndicator(),
            ),
          if (failure != null)
            Padding(
              padding: const EdgeInsets.only(top: 12),
              child: Text(
                savedFailureText(
                  failure,
                  'That did not work. Please try again.',
                ),
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            ),
          if (_preview case final preview?) ..._previewOf(preview),
        ],
      ),
    );
  }

  Widget _heading(String text) => Padding(
    padding: const EdgeInsets.only(top: 20, bottom: 8),
    child: Semantics(
      header: true,
      child: Text(text, style: Theme.of(context).textTheme.titleMedium),
    ),
  );

  Widget _groupBy() => DropdownButtonFormField<String?>(
    initialValue: _draft.groupBy,
    isExpanded: true,
    decoration: const InputDecoration(labelText: 'One row for each'),
    items: [
      const DropdownMenuItem(child: Text('Class')),
      for (final key in _figures.groupings)
        DropdownMenuItem(value: key, child: Text(_figures.labelOf(key))),
    ],
    onChanged: (key) => _change(_draft.copyWith(groupBy: () => key)),
  );

  List<Widget> _columnChoices() {
    final known = {
      for (final f in _figures.fields.followedBy(_figures.figures)) f.key,
    };
    return [
      if (_draft.groupBy == null) _chips('The class', _figures.fields),
      for (final group in _figures.groups) _chips(group.title, group.figures),
      // A figure there no longer is: the server refuses it until it is out.
      for (final key in _draft.columns)
        if (!known.contains(key))
          ListTile(
            contentPadding: EdgeInsets.zero,
            title: Text('$key is no longer available'),
            trailing: IconButton(
              tooltip: 'Remove $key',
              icon: const Icon(Icons.close),
              onPressed: () => _toggle(key, false),
            ),
          ),
    ];
  }

  Widget _chips(String title, List<ReportFigure> figures) => Padding(
    padding: const EdgeInsets.only(bottom: 12),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(title),
        const SizedBox(height: 4),
        Wrap(
          spacing: 8,
          runSpacing: 4,
          children: [
            for (final f in figures)
              FilterChip(
                label: Text(f.label),
                tooltip: f.rule,
                selected: _draft.columns.contains(f.key),
                onSelected: (on) => _toggle(f.key, on),
              ),
          ],
        ),
      ],
    ),
  );

  /// The chosen columns, to drag into order.
  Widget _order() {
    final shown = _draft.shown(_figures);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const Text('Drag the columns into the order to show them.'),
        ReorderableListView(
          shrinkWrap: true,
          physics: const NeverScrollableScrollPhysics(),
          buildDefaultDragHandles: false,
          onReorderItem: _move,
          children: [
            for (final (index, key) in shown.indexed)
              ListTile(
                key: ValueKey(key),
                dense: true,
                contentPadding: EdgeInsets.zero,
                title: Text(_figures.labelOf(key)),
                trailing: ReorderableDragStartListener(
                  index: index,
                  child: const Icon(Icons.drag_handle),
                ),
              ),
          ],
        ),
      ],
    );
  }

  List<Widget> _conditions(SavedFilters? choices) => [
    for (final condition in _draft.conditionsInForce())
      ListTile(
        contentPadding: EdgeInsets.zero,
        title: Text(condition.inWords(_figures)),
        trailing: IconButton(
          tooltip: 'Remove this condition',
          icon: const Icon(Icons.close),
          onPressed: () => _change(
            _draft.copyWith(
              conditions: [
                for (final c in _draft.conditions)
                  if (!identical(c, condition)) c,
              ],
            ),
          ),
        ),
      ),
    Align(
      alignment: Alignment.centerLeft,
      child: TextButton.icon(
        onPressed: () => _addCondition(choices),
        icon: const Icon(Icons.add),
        label: const Text('Add a condition'),
      ),
    ),
  ];

  List<Widget> _orderAndPeriod(SavedFilters? choices) {
    final orders = _draft.orders(_figures);
    final orderBy = orders.contains(_draft.orderBy) ? _draft.orderBy : null;
    return [
      DropdownButtonFormField<String?>(
        // The choices change with the columns: a new field for new choices.
        key: ValueKey(orders.join(' ')),
        initialValue: orderBy,
        isExpanded: true,
        decoration: const InputDecoration(labelText: 'Order by'),
        items: [
          const DropdownMenuItem(child: Text('The usual class order')),
          for (final key in orders)
            DropdownMenuItem(value: key, child: Text(_figures.labelOf(key))),
        ],
        onChanged: (key) => _change(_draft.copyWith(orderBy: () => key)),
      ),
      if (orderBy != null)
        SwitchListTile(
          contentPadding: EdgeInsets.zero,
          title: const Text('Highest or last first'),
          value: _draft.descending,
          onChanged: (on) => _change(_draft.copyWith(descending: on)),
        ),
      const SizedBox(height: 12),
      DropdownButtonFormField<int>(
        initialValue: _draft.days,
        isExpanded: true,
        decoration: const InputDecoration(
          labelText: 'Period',
          helperText: 'Up to yesterday, each time the report is opened.',
        ),
        items: [
          for (final days in {..._figures.days, _draft.days})
            DropdownMenuItem(value: days, child: Text('The last $days days')),
        ],
        onChanged: (days) => _change(_draft.copyWith(days: days)),
      ),
      if (choices != null && choices.genderChoices.length > 1) ...[
        const SizedBox(height: 12),
        SegmentedButton<int>(
          segments: [
            for (final g in choices.genderChoices)
              ButtonSegment(value: g, label: Text(g == 2 ? 'Ladies' : 'Gents')),
          ],
          selected: {_draft.gender ?? choices.gender},
          onSelectionChanged: (choice) =>
              _change(_draft.copyWith(gender: choice.first)),
        ),
      ],
    ];
  }

  List<Widget> _previewOf(SavedReport report) => [
    _heading('Preview'),
    Text(report.scopeNote),
    const SizedBox(height: 12),
    if (report.rows.isEmpty)
      const Text('There is nothing to show.')
    else ...[
      SavedTable(
        columns: report.columns,
        rows: [for (final r in report.rows.take(_previewRows)) r.cells],
      ),
      if (report.rows.length > _previewRows)
        Text('The first $_previewRows of ${report.rows.length} rows.'),
    ],
  ];
}
