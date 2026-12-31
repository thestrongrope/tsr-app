import 'package:flutter/material.dart';

import '../models/teams.dart';

const _maxName = 100;

/// What "New team" collects.
typedef NewTeam = ({String name, int gender});

/// The name and the side (asked only when the caller reaches both).
class NewTeamDialog extends StatefulWidget {
  const NewTeamDialog({super.key, required this.list});

  final TeamsList list;

  @override
  State<NewTeamDialog> createState() => _NewTeamDialogState();
}

class _NewTeamDialogState extends State<NewTeamDialog> {
  final _name = TextEditingController();
  late int _gender = widget.list.genders.first;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  void _create() {
    final name = _name.text.trim();
    if (name.isEmpty) return;
    Navigator.pop<NewTeam>(context, (name: name, gender: _gender));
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
            TeamNameField(controller: _name, onChanged: () => setState(() {})),
            if (widget.list.genders.length > 1)
              Wrap(
                spacing: 8,
                children: [
                  for (final gender in widget.list.genders)
                    ChoiceChip(
                      label: Text(sideLabel(gender)),
                      selected: _gender == gender,
                      onSelected: (_) => setState(() => _gender = gender),
                    ),
                ],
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
class RenameDialog extends StatefulWidget {
  const RenameDialog({
    super.key,
    required this.name,
    this.title = 'Rename team',
    this.label = 'Team name',
  });

  final String name;
  final String title;
  final String label;

  @override
  State<RenameDialog> createState() => _RenameDialogState();
}

class _RenameDialogState extends State<RenameDialog> {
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
      title: Text(widget.title),
      content: SingleChildScrollView(
        child: TeamNameField(
          controller: _name,
          label: widget.label,
          onChanged: () => setState(() {}),
        ),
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

/// The name of a team or a group.
class TeamNameField extends StatelessWidget {
  const TeamNameField({
    super.key,
    required this.controller,
    required this.onChanged,
    this.label = 'Team name',
  });

  final String label;
  final TextEditingController controller;
  final VoidCallback onChanged;

  @override
  Widget build(BuildContext context) => TextField(
    key: const ValueKey('team-name'),
    controller: controller,
    maxLength: _maxName,
    textCapitalization: TextCapitalization.words,
    decoration: InputDecoration(labelText: label),
    onChanged: (_) => onChanged(),
  );
}
