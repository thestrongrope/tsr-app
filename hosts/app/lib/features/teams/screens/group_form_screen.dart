import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/content_width_cap.dart';
import '../../../core/widgets/tab_bar_inset.dart';
import '../models/teams.dart';
import '../widgets/team_dialogs.dart';

/// What the form pops.
typedef GroupForm = ({String name, int gender, List<int> teamIds});

/// A new group's name, side and teams, or, with [group], its teams only.
class GroupFormScreen extends StatefulWidget {
  const GroupFormScreen({super.key, required this.list, this.group});

  final TeamsList list;
  final TeamGroup? group;

  @override
  State<GroupFormScreen> createState() => _GroupFormScreenState();
}

class _GroupFormScreenState extends State<GroupFormScreen> {
  final _name = TextEditingController();
  late int _gender = widget.group?.gender ?? widget.list.genders.first;
  late final Set<int> _chosen = {...?widget.group?.teams.map((t) => t.id)};
  String _filter = '';

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  void _done() => Navigator.of(context).pop<GroupForm>((
    name: _name.text.trim(),
    gender: _gender,
    teamIds: _chosen.toList()..sort(),
  ));

  @override
  Widget build(BuildContext context) {
    final isNew = widget.group == null;
    final wanted = _filter.trim().toLowerCase();
    final teams = [
      for (final t in widget.list.teams)
        if (t.gender == _gender && t.name.toLowerCase().contains(wanted)) t,
    ];
    return Scaffold(
      backgroundColor: AppTheme.backgroundLight,
      appBar: AppBar(title: Text(isNew ? 'New group' : 'Choose teams')),
      body: ContentWidthCap(
        child: ListView(
          padding: withTabBarInset(
            context,
            const EdgeInsets.all(AppTheme.screenPadding),
          ),
          children: [
            if (isNew) ...[
              TeamNameField(
                controller: _name,
                label: 'Group name',
                onChanged: () => setState(() {}),
              ),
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
                          _chosen.clear();
                        }),
                      ),
                  ],
                ),
              const SizedBox(height: AppTheme.spacingMD),
            ],
            Align(
              alignment: Alignment.centerLeft,
              child: FilledButton(
                key: const ValueKey('group-form-save'),
                onPressed: isNew && _name.text.trim().isEmpty ? null : _done,
                child: Text(isNew ? 'Create group' : 'Save'),
              ),
            ),
            const SizedBox(height: AppTheme.spacingMD),
            TextField(
              key: const ValueKey('pick-filter'),
              decoration: const InputDecoration(
                labelText: 'Filter teams by name',
                prefixIcon: Icon(Icons.search),
              ),
              onChanged: (text) => setState(() => _filter = text),
            ),
            if (teams.isEmpty)
              const Padding(
                padding: EdgeInsets.all(AppTheme.spacingMD),
                child: Text('No teams to choose.'),
              ),
            for (final team in teams)
              CheckboxListTile(
                key: ValueKey('pick-team-${team.id}'),
                title: Text(team.name),
                controlAffinity: ListTileControlAffinity.leading,
                value: _chosen.contains(team.id),
                onChanged: (on) => setState(
                  () => on == true
                      ? _chosen.add(team.id)
                      : _chosen.remove(team.id),
                ),
              ),
          ],
        ),
      ),
    );
  }
}
