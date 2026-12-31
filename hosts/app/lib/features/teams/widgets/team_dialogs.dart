import 'package:flutter/material.dart';

import '../models/teams.dart';

const _maxName = 100;

/// What "New team" collects.
typedef NewTeam = ({String name, int gender, int? parentId});

/// The name, the side (asked only when the caller reaches both) and the parent.
class NewTeamDialog extends StatefulWidget {
  const NewTeamDialog({super.key, required this.list});

  final TeamsList list;

  @override
  State<NewTeamDialog> createState() => _NewTeamDialogState();
}

class _NewTeamDialogState extends State<NewTeamDialog> {
  final _name = TextEditingController();
  late int _gender = widget.list.genders.first;

  /// 0 for none.
  int _parent = 0;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  void _create() {
    final name = _name.text.trim();
    if (name.isEmpty) return;
    Navigator.pop<NewTeam>(context, (
      name: name,
      gender: _gender,
      parentId: _parent == 0 ? null : _parent,
    ));
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('New team'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            _NameField(controller: _name, onChanged: () => setState(() {})),
            if (widget.list.genders.length > 1)
              Wrap(
                spacing: 8,
                children: [
                  for (final gender in widget.list.genders)
                    ChoiceChip(
                      label: Text(sideLabel(gender)),
                      selected: _gender == gender,
                      onSelected: (_) => setState(() {
                        _gender = gender;
                        _parent = 0;
                      }),
                    ),
                ],
              ),
            DropdownButtonFormField<int>(
              key: ValueKey('parent-of-side-$_gender'),
              initialValue: _parent,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Parent team'),
              items: [
                const DropdownMenuItem(value: 0, child: Text('None')),
                for (final team in widget.list.teams)
                  if (team.gender == _gender)
                    DropdownMenuItem(value: team.id, child: Text(team.name)),
              ],
              onChanged: (value) => _parent = value ?? 0,
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Back'),
        ),
        TextButton(
          onPressed: _name.text.trim().isEmpty ? null : _create,
          child: const Text('Create'),
        ),
      ],
    );
  }
}

/// Pops the new name, or null when nothing is to change.
class RenameTeamDialog extends StatefulWidget {
  const RenameTeamDialog({super.key, required this.name});

  final String name;

  @override
  State<RenameTeamDialog> createState() => _RenameTeamDialogState();
}

class _RenameTeamDialogState extends State<RenameTeamDialog> {
  late final _name = TextEditingController(text: widget.name);

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final name = _name.text.trim();
    return AlertDialog(
      title: const Text('Rename team'),
      content: SingleChildScrollView(
        child: _NameField(controller: _name, onChanged: () => setState(() {})),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(context),
          child: const Text('Back'),
        ),
        TextButton(
          onPressed: name.isEmpty
              ? null
              : () => Navigator.pop(context, name == widget.name ? null : name),
          child: const Text('Save'),
        ),
      ],
    );
  }
}

class _NameField extends StatelessWidget {
  const _NameField({required this.controller, required this.onChanged});

  final TextEditingController controller;
  final VoidCallback onChanged;

  @override
  Widget build(BuildContext context) => TextField(
    key: const ValueKey('team-name'),
    controller: controller,
    maxLength: _maxName,
    textCapitalization: TextCapitalization.words,
    decoration: const InputDecoration(labelText: 'Team name'),
    onChanged: (_) => onChanged(),
  );
}
