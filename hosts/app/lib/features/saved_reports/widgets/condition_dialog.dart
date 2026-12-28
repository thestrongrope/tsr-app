import 'package:flutter/material.dart';

import '../models/report_draft.dart';

/// Asks for one condition; null when closed without one. [choices] are the
/// names there are for each place.
Future<ReportCondition?> askCondition(
  BuildContext context, {
  required ReportFigures figures,
  required bool grouped,
  required Map<String, List<String>> choices,
}) => showDialog<ReportCondition>(
  context: context,
  builder: (_) =>
      _ConditionDialog(figures: figures, grouped: grouped, choices: choices),
);

class _ConditionDialog extends StatefulWidget {
  const _ConditionDialog({
    required this.figures,
    required this.grouped,
    required this.choices,
  });

  final ReportFigures figures;
  final bool grouped;
  final Map<String, List<String>> choices;

  @override
  State<_ConditionDialog> createState() => _ConditionDialogState();
}

class _ConditionDialogState extends State<_ConditionDialog> {
  String? _field;
  String _comparison = 'atLeast';
  num? _value;
  final Set<String> _names = {};

  bool get _isPlace => widget.choices.containsKey(_field);

  ReportCondition? get _condition {
    final field = _field;
    if (field == null) return null;
    if (_isPlace) {
      return _names.isEmpty
          ? null
          : ReportCondition.place(field, [
              for (final name in widget.choices[field]!)
                if (_names.contains(name)) name,
            ]);
    }
    final value = _value;
    return value == null || value < 0
        ? null
        : ReportCondition.figure(field, _comparison, value);
  }

  @override
  Widget build(BuildContext context) {
    final condition = _condition;
    final figures = widget.figures;
    return AlertDialog(
      title: const Text('Add a condition'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            DropdownButtonFormField<String>(
              initialValue: _field,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Only show where'),
              items: [
                for (final key in [
                  for (final place in widget.choices.keys)
                    if (widget.choices[place]!.isNotEmpty) place,
                  if (widget.grouped) 'classes',
                  for (final f in figures.figures) f.key,
                ])
                  DropdownMenuItem(
                    value: key,
                    child: Text(figures.labelOf(key)),
                  ),
              ],
              onChanged: (field) => setState(() {
                _field = field;
                _names.clear();
              }),
            ),
            const SizedBox(height: 12),
            if (_isPlace)
              for (final name in widget.choices[_field]!)
                CheckboxListTile(
                  contentPadding: EdgeInsets.zero,
                  title: Text(name),
                  value: _names.contains(name),
                  onChanged: (on) => setState(
                    () => on == true ? _names.add(name) : _names.remove(name),
                  ),
                )
            else if (_field != null) ...[
              DropdownButtonFormField<String>(
                initialValue: _comparison,
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'Is'),
                items: [
                  for (final c in reportComparisons.entries)
                    DropdownMenuItem(value: c.key, child: Text(c.value)),
                ],
                onChanged: (c) => setState(() => _comparison = c!),
              ),
              const SizedBox(height: 12),
              TextField(
                keyboardType: const TextInputType.numberWithOptions(
                  decimal: true,
                ),
                decoration: InputDecoration(
                  labelText: 'Number',
                  suffixText: figures.isPercent(_field!) ? '%' : null,
                ),
                onChanged: (text) =>
                    setState(() => _value = num.tryParse(text.trim())),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        TextButton(
          onPressed: condition == null
              ? null
              : () => Navigator.of(context).pop(condition),
          child: const Text('Add'),
        ),
      ],
    );
  }
}
